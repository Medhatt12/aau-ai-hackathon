import { BEN, EMMA, FELIX } from '../support/env';
import { expect, test } from '../support/fixtures';
import {
  addDays,
  Api,
  cleanupBookings,
  clock,
  findFreeDay,
  iso,
  problemKey,
  reserveWrites,
  SEED,
  utcOf,
  viennaMinutes,
  viennaToday,
  type BookingDto,
} from '../support/booking';

/**
 * FEAT-002 black-box API acceptance (ITER-01-T05, QA) against the running stack — independent of backend tests.
 * US-003 AC1–AC6, US-004 AC1–AC7/AC9, US-005 AC1–AC4 (AC3: 3 demo users, see report deviation), US-006 AC2–AC4,
 * SR-BKG spot checks (IDOR 403/404, BR-009 for Ben, error-body leakage, CSRF on B1).
 * Sessions come from global setup (no extra logins). Every created booking is cancelled in afterEach.
 * "D" = first free weekday from today+2 (no active bookings in the seeded rooms, none of the demo users busy).
 */
test.describe.configure({ mode: 'serial', timeout: 240_000 });

const RUN = Date.now().toString(36);
let emma: Api;
let ben: Api;
let felix: Api;
let D: string;
/** Current-slot booking created in US-004-AC3 — re-used by US-006-AC4 (already started, cannot be cancelled). */
let startedBooking: BookingDto | null = null;

const ids = (rooms: { roomId: string }[]): string[] => rooms.map((r) => r.roomId);

test.beforeAll(async () => {
  emma = await Api.as(EMMA);
  ben = await Api.as(BEN);
  felix = await Api.as(FELIX);
  D = await findFreeDay(2);
  test.info().annotations.push({ type: 'D', description: D });
});

test.afterEach(async () => {
  const log = await cleanupBookings();
  if (log.length) test.info().annotations.push({ type: 'cleanup', description: log.join('; ') });
});

test.afterAll(async () => {
  await emma?.dispose();
  await ben?.dispose();
  await felix?.dispose();
});

test('US-003-AC1/AC2/AC6/AC4 (API): availability excludes booked Orion; capacity filter; BR-009 schedule; cancel frees the slot', async () => {
  test.info().annotations.push({ type: 'D', description: D });
  const title = `QA-secret-Ben-${RUN}`;
  const benBooking = await ben.book('orion', D, '10:00', '11:00', 3, title);
  expect(benBooking.status, benBooking.text).toBe(201);
  expect(benBooking.body.status).toBe('Confirmed');

  // AC1: D 10:30–11:30, 4 people → Vega + Lyra available, Orion not.
  const r4 = await emma.availability(utcOf(D, '10:30'), utcOf(D, '11:30'), 4);
  expect(r4.status).toBe(200);
  test.info().annotations.push({ type: 'AC1 R2 (4 people)', description: ids(r4.body).join(',') });
  expect(ids(r4.body)).toEqual(expect.arrayContaining(['vega', 'lyra']));
  expect(ids(r4.body)).not.toContain('orion');
  expect(r4.body.every((r) => r.capacity >= 4)).toBe(true);
  // SR-BKG-07: R2 returns exactly the Room fields.
  for (const room of r4.body) expect(Object.keys(room).sort()).toEqual(['capacity', 'equipment', 'name', 'roomId']);

  // AC2: 8 people → only rooms with capacity ≥ 8 (Lyra; seed also has Polaris 8 and Cygnus 10).
  const r8 = await emma.availability(utcOf(D, '10:30'), utcOf(D, '11:30'), 8);
  expect(r8.status).toBe(200);
  test.info().annotations.push({ type: 'AC2 R2 (8 people)', description: ids(r8.body).join(',') });
  expect(ids(r8.body)).toContain('lyra');
  expect(r8.body.every((r) => r.capacity >= 8)).toBe(true);
  for (const small of ['orion', 'vega', 'nova']) expect(ids(r8.body)).not.toContain(small);

  // AC6 / BR-009 / SR-BKG-06: Emma sees only time + status for Ben's booking.
  const emmaView = await emma.scheduleDay('orion', D);
  expect(emmaView.status).toBe(200);
  expect(emmaView.body).toHaveLength(1);
  const item = emmaView.body[0];
  test.info().annotations.push({ type: 'AC6 R3 item keys (Emma)', description: Object.keys(item).sort().join(',') });
  expect(Object.keys(item).sort()).toEqual(['endUtc', 'isOwn', 'startUtc', 'status']);
  expect(item).toMatchObject({ isOwn: false, status: 'Confirmed' });
  expect(Date.parse(String(item.startUtc))).toBe(Date.parse(utcOf(D, '10:00')));
  expect(Date.parse(String(item.endUtc))).toBe(Date.parse(utcOf(D, '11:00')));
  expect(emmaView.text).not.toContain(title);
  expect(emmaView.text).not.toContain('Ben');
  expect(emmaView.text).not.toContain(benBooking.body.bookingId);

  // Booker and FM views (contrast): Ben sees his title/ID, Felix sees title + booker.
  const benView = await ben.scheduleDay('orion', D);
  expect(benView.body[0]).toMatchObject({ isOwn: true, title, bookingId: benBooking.body.bookingId });
  const felixView = await felix.scheduleDay('orion', D);
  expect(felixView.body[0]).toMatchObject({ isOwn: false, title, bookerDisplayName: 'Ben', bookingId: benBooking.body.bookingId });

  // AC4 (cancel variant, V-03): Ben cancels before start → Orion available for 10:15–11:00 and 10:00–11:00.
  const cancelled = await ben.cancel(benBooking.body.bookingId);
  expect(cancelled.status, cancelled.text).toBe(200);
  expect(cancelled.body.status).toBe('Cancelled');
  for (const [from, to] of [
    ['10:15', '11:00'],
    ['10:00', '11:00'],
  ]) {
    const r = await emma.availability(utcOf(D, from), utcOf(D, to), 4);
    expect(r.status).toBe(200);
    expect(ids(r.body), `Orion available ${from}–${to} after cancel`).toContain('orion');
  }
  // Non-owners never see terminal bookings on R3 (SR-BKG-06).
  expect((await emma.scheduleDay('orion', D)).body).toEqual([]);
});

test('US-003-AC3 (API side, V-02/OQ-02): R2 rejects invalid slots with the booking messages; no results', async () => {
  const today = viennaToday();
  const cases: [string, string, string, string, string][] = [
    ['end ≤ start', utcOf(D, '11:00'), utcOf(D, '10:00'), 'validation.failed', 'End time must be after start time'],
    ['4 h 15 min', utcOf(D, '10:00'), utcOf(D, '14:15'), 'booking.duration-out-of-range', 'Duration must be between 15 minutes and 4 hours'],
    ['T+15 days', utcOf(addDays(today, 15), '10:00'), utcOf(addDays(today, 15), '11:00'), 'booking.outside-horizon', 'Bookings are possible up to 14 days ahead'],
    ['06:45–07:30', utcOf(D, '06:45'), utcOf(D, '07:30'), 'booking.outside-bookable-hours', 'Bookable hours are 07:00–22:00'],
  ];
  for (const [label, start, end, code, message] of cases) {
    const r = await emma.availability(start, end, 2);
    test.info().annotations.push({ type: `R2 ${label}`, description: `${r.status} ${r.body?.code} "${r.body?.detail}" ${JSON.stringify(r.body?.errors ?? {})}` });
    expect(r.status, label).toBe(400);
    expect(r.body.code, label).toBe(code);
    expect(r.text, label).toContain(message);
    expect(Array.isArray(r.body), `${label}: no result list`).toBe(false);
  }
});

test('US-004-AC2/AC3/AC4/AC6/AC7/AC9 (API): rule rejections with exact messages; boundary cases accepted', async () => {
  const today = viennaToday();
  const expectReject = async (label: string, body: Record<string, unknown>, status: number, code: string, detail: string) => {
    const r = await emma.create(body);
    test.info().annotations.push({ type: label, description: `${r.status} ${r.body?.code} "${r.body?.detail}"` });
    expect(r.status, `${label}: ${r.text}`).toBe(status);
    expect(r.body.code, label).toBe(code);
    expect(r.body.detail, label).toBe(detail);
  };
  const slot = (room: string, date: string, from: string, to: string, attendees = 1) => ({
    roomId: room,
    startUtc: utcOf(date, from),
    endUtc: utcOf(date, to),
    attendees,
  });

  // AC2 (PO-DEC-ITER01-9 / V-10)
  await expectReject('AC2 10 min (14:00–14:10)', slot('vega', D, '14:00', '14:10'), 400, 'booking.misaligned', 'Start and end must be on 15-minute boundaries');
  await expectReject('AC2 4 h 15 min (14:00–18:15)', slot('vega', D, '14:00', '18:15'), 400, 'booking.duration-out-of-range', 'Duration must be between 15 minutes and 4 hours');
  // AC6 misaligned start 14:10
  await expectReject('AC6 start 14:10', slot('vega', D, '14:10', '15:10'), 400, 'booking.misaligned', 'Start and end must be on 15-minute boundaries');
  // AC7 capacity
  await expectReject('AC7 Orion 7 attendees', slot('orion', D, '14:00', '15:00', 7), 400, 'booking.capacity-exceeded', 'Room capacity is 6');
  // AC9 bookable hours
  await expectReject('AC9 21:30–22:30', slot('lyra', D, '21:30', '22:30'), 400, 'booking.outside-bookable-hours', 'Bookable hours are 07:00–22:00');
  await expectReject('AC9 06:45–07:30', slot('lyra', D, '06:45', '07:30'), 400, 'booking.outside-bookable-hours', 'Bookable hours are 07:00–22:00');
  // AC4 horizon
  await expectReject('AC4 T+15', slot('lyra', addDays(today, 15), '10:00', '11:00'), 400, 'booking.outside-horizon', 'Bookings are possible up to 14 days ahead');

  // Nothing persisted by the rejections.
  const mine = await emma.mineDefault();
  expect((mine.body as BookingDto[]).filter((b) => b.startUtc.startsWith(D) && b.status === 'Confirmed')).toEqual([]);

  // AC9 accepted case 21:00–22:00 and AC4 boundary T+14.
  const late = await emma.create(slot('lyra', D, '21:00', '22:00'));
  expect(late.status, late.text).toBe(201);
  const t14 = addDays(today, 14);
  const free14 = await emma.availability(utcOf(t14, '07:00'), utcOf(t14, '07:15'), 1);
  const room14 = ids(free14.body)[0];
  expect(room14, 'some room free on T+14 07:00').toBeTruthy();
  const edge = await emma.create(slot(room14, t14, '07:00', '07:15'));
  test.info().annotations.push({ type: 'AC4 T+14 07:00–07:15', description: `${edge.status} ${room14}` });
  expect(edge.status, edge.text).toBe(201);
  // AC9: 21:00–22:00 cancel needed before AC5 limit test; afterEach cancels both.

  // AC3: start before the current slot rejected; current slot accepted (V-05: exact 13:20 case is backend-clock tested).
  const nowMin = viennaMinutes();
  const current = Math.floor(nowMin / 15) * 15;
  if (current - 15 >= 7 * 60 && current + 15 <= 22 * 60) {
    const past = await emma.create(slot('lyra', today, clock(current - 15), clock(current + 15)));
    test.info().annotations.push({ type: 'AC3 previous slot', description: `${clock(current - 15)} → ${past.status} ${past.body?.code} "${past.body?.detail}"` });
    expect(past.status, past.text).toBe(400);
    expect(past.body.code).toBe('booking.start-in-past');
    const free = await emma.availability(utcOf(today, clock(current)), utcOf(today, clock(current + 15)), 1);
    expect(free.status, free.text).toBe(200);
    const room = ids(free.body).find((id) => id !== 'lyra') ?? ids(free.body)[0];
    expect(room, 'a room is free in the current slot').toBeTruthy();
    const now = await emma.create(slot(room, today, clock(current), clock(current + 15)), { register: false });
    test.info().annotations.push({ type: 'AC3 current slot', description: `${room} ${clock(current)}–${clock(current + 15)} → ${now.status}` });
    expect(now.status, now.text).toBe(201);
    startedBooking = now.body;
  } else {
    test.info().annotations.push({ type: 'AC3', description: `NOT_RUN: current slot ${clock(current)} outside 07:15–21:45` });
  }
});

test('US-004-AC1 + AC5 (API): booking persisted Confirmed, blocks others; user overlap; 6th active booking rejected', async () => {
  const sprint = await emma.book('vega', D, '14:00', '15:00', 3, 'Sprint review');
  expect(sprint.status, sprint.text).toBe(201);
  expect(sprint.body).toMatchObject({ roomId: 'vega', attendees: 3, title: 'Sprint review', status: 'Confirmed' });
  const mine = await emma.mineDefault();
  expect((mine.body as BookingDto[]).some((b) => b.bookingId === sprint.body.bookingId && b.status === 'Confirmed')).toBe(true);
  const benR2 = await ben.availability(utcOf(D, '14:00'), utcOf(D, '15:00'), 1);
  expect(ids(benR2.body)).not.toContain('vega');
  const benTry = await ben.book('vega', D, '14:00', '15:00', 1);
  expect(benTry.status).toBe(409);
  expect(benTry.body.code).toBe('booking.room-conflict');

  // AC5 (a) overlap with own booking in another room.
  const overlap = await emma.book('lyra', D, '14:30', '15:30', 1);
  expect(overlap.status, overlap.text).toBe(409);
  expect(overlap.body).toMatchObject({ code: 'booking.user-overlap', detail: 'You already have a booking at this time' });

  // AC5 (b) BR-007 limit: fill up to 5 active (Confirmed/CheckedIn, end > now), then a 6th is rejected.
  const activeNow = async () =>
    ((await emma.mineDefault()).body as BookingDto[]).filter(
      (b) => (b.status === 'Confirmed' || b.status === 'CheckedIn') && Date.parse(b.endUtc) > Date.now(),
    ).length;
  const hours = ['16:00', '17:00', '18:00', '19:00', '20:00'];
  let active = await activeNow();
  test.info().annotations.push({ type: 'AC5 Emma active before fill', description: String(active) });
  for (const h of hours) {
    if (active >= 5) break;
    const r = await emma.book('lyra', D, h, clock(Number(h.slice(0, 2)) * 60 + 30), 1);
    expect(r.status, r.text).toBe(201);
    active++;
  }
  expect(await activeNow()).toBe(5);
  const sixth = await emma.book('lyra', D, '21:00', '21:15', 1);
  test.info().annotations.push({ type: 'AC5 6th booking', description: `${sixth.status} ${sixth.body?.code} "${sixth.body?.detail}"` });
  expect(sixth.status, sixth.text).toBe(409);
  expect(sixth.body.code).toBe('booking.limit-reached');
  expect(await activeNow()).toBe(5);
});

test('US-005-AC1/AC2/AC4 + US-006-AC3 + SR-BKG IDOR (API): conflict rejected identically, half-open, 403/404, FM cancel with reason', async () => {
  const marker = `QA-marker-Emma-${RUN}`;
  const emmaB = await emma.book('orion', D, '10:00', '11:00', 2, marker);
  expect(emmaB.status, emmaB.text).toBe(201);
  const id = emmaB.body.bookingId;

  // AC1 + AC4: Ben's conflicting request (direct API, twice) → identical 409 "Room already booked"; nothing persisted.
  const c1 = await ben.book('orion', D, '10:30', '11:30', 2);
  const c2 = await ben.create({ roomId: 'orion', startUtc: utcOf(D, '10:30'), endUtc: utcOf(D, '11:30'), attendees: 2 });
  test.info().annotations.push({ type: 'US-005 conflict problem', description: c1.text });
  for (const c of [c1, c2]) {
    expect(c.status).toBe(409);
    expect(c.body).toMatchObject({ code: 'booking.room-conflict', detail: 'Room already booked' });
    // SR-BKG-07: no foreign booking data in the error body.
    for (const secret of [marker, 'Emma', id]) expect(c.text).not.toContain(secret);
  }
  expect(problemKey(c1.body)).toBe(problemKey(c2.body));
  const benMine = await ben.mineDefault();
  // Only active bookings matter (Ben's own cancelled booking from the US-003 test is legitimately listed).
  expect(
    (benMine.body as BookingDto[]).filter(
      (b) => b.roomId === 'orion' && b.status === 'Confirmed' && viennaToday(new Date(b.startUtc)) === D,
    ),
  ).toEqual([]);

  // AC2: half-open intervals — adjacent slots on both sides are accepted.
  for (const [from, to] of [
    ['11:00', '12:00'],
    ['09:00', '10:00'],
  ]) {
    const r = await ben.book('orion', D, from, to, 2);
    expect(r.status, `Ben Orion ${from}–${to}: ${r.text}`).toBe(201);
  }

  // BR-009 for Ben on the schedule: Emma's booking shows time + status only.
  const benView = await ben.scheduleDay('orion', D);
  const emmaItem = (benView.body as Record<string, unknown>[]).find((i) => i.isOwn === false);
  expect(emmaItem && Object.keys(emmaItem).sort()).toEqual(['endUtc', 'isOwn', 'startUtc', 'status']);
  expect(benView.text).not.toContain(marker);
  expect(benView.text).not.toContain(id);

  // US-006-AC3 / SR-BKG-02/03 / V-11: Ben cancels Emma's booking → 403 without details; B3 → 404 equal to unknown id.
  const idor = await ben.cancel(id);
  test.info().annotations.push({ type: 'IDOR Ben B4', description: `${idor.status} ${idor.text}` });
  expect(idor.status).toBe(403);
  expect(idor.body.code).toBe('auth.forbidden');
  for (const secret of [marker, 'Emma', id, 'orion']) expect(idor.text).not.toContain(secret);
  const idorNoReason = await ben.cancel(id, { reason: 'x' });
  expect(idorNoReason.status).toBe(403);
  const b3 = await ben.get(id);
  const unknown = await ben.get('3f2504e0-4f89-41d3-9a0c-0305e82c3301');
  test.info().annotations.push({ type: 'IDOR Ben B3', description: `${b3.status} vs unknown ${unknown.status}` });
  expect(b3.status).toBe(404);
  expect(problemKey(b3.body)).toBe(problemKey(unknown.body));
  expect((await emma.get(id)).body.status).toBe('Confirmed');

  // Felix: no reason → 400; whitespace → 400; "Room maintenance" → Cancelled with recorded reason.
  const noReason = await felix.cancel(id, {});
  expect(noReason.status, noReason.text).toBe(400);
  expect(noReason.body.code).toBe('booking.cancel-reason-required');
  const blank = await felix.cancel(id, { reason: '   ' });
  expect(blank.status).toBe(400);
  const fm = await felix.cancel(id, { reason: 'Room maintenance' });
  expect(fm.status, fm.text).toBe(200);
  expect(fm.body).toMatchObject({ status: 'Cancelled', cancelReason: 'Room maintenance' });
  const emmaSees = await emma.get(id);
  expect(emmaSees.body).toMatchObject({ status: 'Cancelled', cancelReason: 'Room maintenance' });
  // Reason never visible to other employees on R3.
  expect((await ben.scheduleDay('orion', D)).text).not.toContain('Room maintenance');
  // Freed slot is bookable again.
  const rebook = await ben.book('orion', D, '10:00', '11:00', 2);
  expect(rebook.status, rebook.text).toBe(201);
});

test('US-006-AC2 (API): cancel a booking starting in ~2 h → Cancelled; slot bookable by Ben within 2 s; no EcoPoints', async () => {
  const today = viennaToday();
  const startMin = Math.ceil((viennaMinutes() + 120) / 15) * 15;
  // Same day only if the slot lies inside bookable hours 07:00–22:00 (QA ITER-04: run after 00:00 picked 02:15 → 400).
  const sameDay = startMin >= 7 * 60 && startMin + 60 <= 22 * 60;
  const date = sameDay ? today : addDays(today, 1);
  const from = sameDay ? clock(startMin) : '09:00';
  const to = clock(Number(from.slice(0, 2)) * 60 + Number(from.slice(3)) + 60);
  const free = await emma.availability(utcOf(date, from), utcOf(date, to), 1);
  const room = ids(free.body)[0];
  expect(room, 'a free room').toBeTruthy();
  test.info().annotations.push({ type: 'AC2 slot', description: `${room} ${date} ${from}–${to}` });
  const b = await emma.book(room, date, from, to, 1);
  expect(b.status, b.text).toBe(201);
  const c = await emma.cancel(b.body.bookingId);
  const t0 = Date.now();
  expect(c.status, c.text).toBe(200);
  expect(c.body.status).toBe('Cancelled');
  const rebook = await ben.book(room, date, from, to, 1);
  const elapsed = Date.now() - t0;
  test.info().annotations.push({ type: 'AC2 cancel → Ben 201 (ms)', description: String(elapsed) });
  expect(rebook.status, rebook.text).toBe(201);
  expect(elapsed).toBeLessThanOrEqual(2_000);
  // No EcoPoints in ITER-01: the booking carries no reward eligibility after an owner cancel.
  test.info().annotations.push({ type: 'AC2 releaseRewardEligible', description: String(c.body.releaseRewardEligible) });
  expect(c.body.releaseRewardEligible ?? null).not.toBe(true);
});

test('US-006-AC4 (API): a started booking cannot be cancelled (409 invalid-state); Ben still 403 first', async () => {
  test.skip(!startedBooking, 'No current-slot booking (US-004-AC3 not run: outside bookable hours)');
  const b = startedBooking!;
  const own = await emma.cancel(b.bookingId);
  test.info().annotations.push({ type: 'AC4 Emma B4 started', description: `${own.status} ${own.body?.code} "${own.body?.detail}"` });
  expect(own.status).toBe(409);
  expect(own.body.code).toBe('booking.invalid-state');
  const fm = await felix.cancel(b.bookingId, { reason: 'Room maintenance' });
  expect(fm.status).toBe(409);
  const other = await ben.cancel(b.bookingId);
  expect(other.status, 'authorization before state (SR-BKG-03)').toBe(403);
  expect((await emma.get(b.bookingId)).body.status).toMatch(/^(Confirmed|Completed)$/);
});

test('US-005-AC3 black-box (deviation: 3 demo users): concurrent POSTs for one slot → exactly one 201', async () => {
  test.setTimeout(420_000);
  const users = [emma, ben, felix];
  const summary: string[] = [];
  const rooms = ['polaris', 'cygnus', 'nova', 'lyra', 'vega'];
  // Variant A: 3 users × 1 request, 5 rounds (different rooms/slots).
  for (let round = 0; round < 5; round++) {
    const room = rooms[round];
    const from = clock((15 + (round % 2)) * 60); // 15:00 / 16:00
    const to = clock((16 + (round % 2)) * 60);
    for (const u of users) await reserveWrites(u.user, 1);
    const results = await Promise.all(users.map((u) => u.book(room, D, from, to, 1, undefined, { reserved: true })));
    const codes = results.map((r) => `${r.status}${r.body?.code ? ' ' + r.body.code : ''}`);
    summary.push(`A${round + 1} ${room} ${from}: ${codes.join(' | ')}`);
    expect(results.filter((r) => r.status === 201), `A${round + 1}: ${codes.join(' | ')}`).toHaveLength(1);
    expect(results.filter((r) => r.status === 409 && r.body.code === 'booking.room-conflict')).toHaveLength(2);
    const sched = await felix.scheduleDay(room, D);
    expect((sched.body as { status: string }[]).filter((i) => i.status === 'Confirmed')).toHaveLength(1);
    await cleanupBookings();
  }
  // Variant B: 10 concurrent requests (Emma ×4, Ben ×3, Felix ×3) for Orion D 15:00–16:00, 2 rounds.
  const senders = [emma, emma, emma, emma, ben, ben, ben, felix, felix, felix];
  for (let round = 0; round < 2; round++) {
    const room = round === 0 ? 'orion' : 'polaris';
    await reserveWrites(EMMA, 4);
    await reserveWrites(BEN, 3);
    await reserveWrites(FELIX, 3);
    const results = await Promise.all(
      senders.map((u) => u.book(room, D, '15:00', '16:00', 1, undefined, { reserved: true })),
    );
    const codes = results.map((r) => `${r.status}${r.body?.code ? ' ' + r.body.code : ''}`);
    summary.push(`B${round + 1} ${room} 15:00 ×10: ${codes.join(' | ')}`);
    expect(results.filter((r) => r.status === 201), `B${round + 1}: ${codes.join(' | ')}`).toHaveLength(1);
    expect(results.filter((r) => r.status === 409)).toHaveLength(9);
    expect(results.filter((r) => r.status >= 500)).toHaveLength(0);
    const sched = await felix.scheduleDay(room, D);
    expect((sched.body as { status: string }[]).filter((i) => i.status === 'Confirmed')).toHaveLength(1);
    await cleanupBookings();
  }
  test.info().annotations.push({ type: 'US-005-AC3 black-box', description: summary.join(' ;; ') });
});

test('US-003-AC5 (stack, 7 seeded rooms): ≥ 20 R2 requests, p95 ≤ 1 s', async () => {
  const times: number[] = [];
  for (let i = 0; i < 25; i++) {
    const r = await felix.availability(utcOf(D, '10:00'), utcOf(D, '11:00'), 1 + (i % 6));
    expect(r.status).toBe(200);
    times.push(r.ms);
  }
  times.sort((a, b) => a - b);
  const p95 = times[Math.ceil(0.95 * times.length) - 1];
  test.info().annotations.push({
    type: 'US-003-AC5 R2 latency (ms)',
    description: `n=25 min=${times[0].toFixed(1)} median=${times[12].toFixed(1)} p95=${p95.toFixed(1)} max=${times[24].toFixed(1)}`,
  });
  expect(p95).toBeLessThanOrEqual(1_000);
});

test('SR-BKG-15 spot check: B1 CSRF — text/plain 415, foreign Origin 403, nothing created', async () => {
  const body = JSON.stringify({ roomId: 'nova', startUtc: utcOf(D, '08:00'), endUtc: utcOf(D, '08:15'), attendees: 1 });
  const plain = await emma.ctx.post('/api/v1/bookings', { data: body, headers: { 'Content-Type': 'text/plain' } });
  const evil = await emma.ctx.post('/api/v1/bookings', {
    data: JSON.parse(body),
    headers: { Origin: 'http://evil.example' },
  });
  test.info().annotations.push({ type: 'CSRF B1', description: `text/plain ${plain.status()}, foreign Origin ${evil.status()}` });
  expect(plain.status()).toBe(415);
  expect(evil.status()).toBe(403);
  const sched = await felix.scheduleDay('nova', D);
  expect((sched.body as { status: string }[]).filter((i) => i.status === 'Confirmed')).toHaveLength(0);
  void iso;
  void SEED;
});
