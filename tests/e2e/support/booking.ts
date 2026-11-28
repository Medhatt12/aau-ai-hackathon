import { expect, request, type APIRequestContext, type APIResponse } from '@playwright/test';
import { BASE_URL, BEN, EMMA, FELIX, storageStateFor, type DemoUser } from './env';

/**
 * ITER-01 QA helpers for FEAT-002 black-box tests against the running stack:
 * Europe/Vienna wall-clock ↔ UTC, typed calls of rest:spacepulse-api@v1 (R2, R3, B1–B4), a per-user write
 * budget (SR-BKG-11: B1 + B4 combined 20/min/user — fixed 1-min window), and a cleanup registry so every
 * booking a test creates is cancelled again (tests stay repeatable; demo data is never touched).
 */

export const ORG_TZ = 'Europe/Vienna';
export const SEED = {
  orion: { id: 'orion', name: 'Orion', capacity: 6 },
  vega: { id: 'vega', name: 'Vega', capacity: 4 },
  lyra: { id: 'lyra', name: 'Lyra', capacity: 12 },
  nova: { id: 'nova', name: 'Nova', capacity: 2 },
  polaris: { id: 'polaris', name: 'Polaris', capacity: 8 },
  cygnus: { id: 'cygnus', name: 'Cygnus', capacity: 10 },
} as const;

// ---------- time (Europe/Vienna) ----------

const partsFmt = new Intl.DateTimeFormat('en-US', {
  timeZone: ORG_TZ,
  hourCycle: 'h23',
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
});

function viennaParts(at: Date): { y: number; mo: number; d: number; h: number; mi: number; s: number } {
  const p = Object.fromEntries(partsFmt.formatToParts(at).map((x) => [x.type, x.value]));
  return { y: +p.year, mo: +p.month, d: +p.day, h: +p.hour, mi: +p.minute, s: +p.second };
}

function offsetMinutes(at: Date): number {
  const p = viennaParts(at);
  return (Date.UTC(p.y, p.mo - 1, p.d, p.h, p.mi, p.s) - Math.floor(at.getTime() / 1000) * 1000) / 60_000;
}

/** Vienna local date (YYYY-MM-DD) + wall clock (HH:mm) → UTC instant (DST-safe). */
export function viennaToUtc(date: string, hhmm: string): Date {
  const [y, mo, d] = date.split('-').map(Number);
  const [h, mi] = hhmm.split(':').map(Number);
  const wall = Date.UTC(y, mo - 1, d, h, mi);
  let utc = wall - offsetMinutes(new Date(wall)) * 60_000;
  utc = wall - offsetMinutes(new Date(utc)) * 60_000;
  return new Date(utc);
}

export const iso = (d: Date): string => d.toISOString();
export const utcOf = (date: string, hhmm: string): string => iso(viennaToUtc(date, hhmm));

export function viennaToday(now: Date = new Date()): string {
  const p = viennaParts(now);
  return `${p.y}-${String(p.mo).padStart(2, '0')}-${String(p.d).padStart(2, '0')}`;
}

/** Minutes since local midnight in Vienna. */
export function viennaMinutes(now: Date = new Date()): number {
  const p = viennaParts(now);
  return p.h * 60 + p.mi;
}

export function addDays(date: string, days: number): string {
  const [y, mo, d] = date.split('-').map(Number);
  const t = new Date(Date.UTC(y, mo - 1, d + days));
  return t.toISOString().slice(0, 10);
}

export const clock = (minutes: number): string =>
  `${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(minutes % 60).padStart(2, '0')}`;

/** "Tue 8 Dec" as rendered by the SPA (formatLocalDate, en-GB short weekday/day/month). */
export function uiDate(date: string): string {
  const [y, mo, d] = date.split('-').map(Number);
  const wd = new Date(Date.UTC(y, mo - 1, d)).getUTCDay();
  const WD = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
  const MON = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
  return `${WD[wd]} ${d} ${MON[mo - 1]}`;
}

function isWeekday(date: string): boolean {
  const [y, mo, d] = date.split('-').map(Number);
  const wd = new Date(Date.UTC(y, mo - 1, d)).getUTCDay();
  return wd >= 1 && wd <= 5;
}

// ---------- write budget (SR-BKG-11) ----------

const WRITE_LIMIT = 18; // < 20 per minute, margin for the fixed window
const writes = new Map<string, number[]>();

/** Blocks until `n` more booking writes (B1/B4) for `user` fit into any 60 s window. */
export async function reserveWrites(user: DemoUser, n = 1): Promise<void> {
  for (;;) {
    const now = Date.now();
    const list = (writes.get(user.key) ?? []).filter((t) => now - t < 61_000);
    writes.set(user.key, list);
    if (list.length + n <= WRITE_LIMIT) {
      for (let i = 0; i < n; i++) list.push(now);
      return;
    }
    const wait = 61_000 - (now - list[list.length + n - WRITE_LIMIT - 1]);
    await new Promise((r) => setTimeout(r, Math.max(250, wait)));
  }
}

// ---------- API client ----------

export interface Problem {
  status?: number;
  code?: string;
  title?: string;
  detail?: string;
  type?: string;
  errors?: Record<string, string[]>;
}

export interface BookingDto {
  bookingId: string;
  roomId: string;
  startUtc: string;
  endUtc: string;
  attendees: number;
  title: string | null;
  status: string;
  cancelReason: string | null;
  [k: string]: unknown;
}

export interface Res<T> {
  status: number;
  body: T;
  text: string;
  headers: Record<string, string>;
  ms: number;
}

async function wrap<T>(p: Promise<APIResponse>): Promise<Res<T>> {
  const t0 = performance.now();
  const r = await p;
  const ms = performance.now() - t0;
  const text = await r.text();
  let body: unknown = null;
  try {
    body = text ? JSON.parse(text) : null;
  } catch {
    body = text;
  }
  return { status: r.status(), body: body as T, text, headers: r.headers(), ms };
}

export class Api {
  private constructor(
    readonly user: DemoUser,
    readonly ctx: APIRequestContext,
  ) {}

  static async as(user: DemoUser): Promise<Api> {
    const ctx = await request.newContext({
      baseURL: BASE_URL,
      storageState: storageStateFor(user),
      extraHTTPHeaders: { Origin: BASE_URL },
    });
    return new Api(user, ctx);
  }

  dispose(): Promise<void> {
    return this.ctx.dispose();
  }

  availability(startUtc: string, endUtc: string, attendees: number) {
    return wrap<{ roomId: string; name: string; capacity: number }[] & Problem>(
      this.ctx.get('/api/v1/rooms/availability', { params: { startUtc, endUtc, attendees: String(attendees) } }),
    );
  }

  schedule(roomId: string, fromUtc: string, toUtc: string) {
    return wrap<Record<string, unknown>[] & Problem>(
      this.ctx.get(`/api/v1/rooms/${encodeURIComponent(roomId)}/schedule`, { params: { fromUtc, toUtc } }),
    );
  }

  /** Schedule of a whole Vienna day (07:00–22:00). */
  scheduleDay(roomId: string, date: string) {
    return this.schedule(roomId, utcOf(date, '07:00'), utcOf(date, '22:00'));
  }

  get(id: string) {
    return wrap<BookingDto & Problem>(this.ctx.get(`/api/v1/bookings/${id}`));
  }

  mine(fromUtc: string, toUtc: string) {
    return wrap<BookingDto[] & Problem>(this.ctx.get('/api/v1/bookings/mine', { params: { fromUtc, toUtc } }));
  }

  /** B2 for the UI window: now − 7 d … today + 15 d (Vienna). */
  mineDefault() {
    const now = new Date();
    return this.mine(iso(new Date(now.getTime() - 7 * 86_400_000)), utcOf(addDays(viennaToday(), 15), '00:00'));
  }

  /** B1. Successful bookings are registered for cleanup. Waits for write budget; retries once on 429. */
  async create(
    body: Record<string, unknown>,
    opts: { register?: boolean; reserved?: boolean } = {},
  ): Promise<Res<BookingDto & Problem>> {
    if (!opts.reserved) await reserveWrites(this.user);
    let res = await wrap<BookingDto & Problem>(this.ctx.post('/api/v1/bookings', { data: body }));
    if (res.status === 429) {
      await new Promise((r) => setTimeout(r, (Number(res.headers['retry-after'] ?? '60') + 1) * 1000));
      res = await wrap<BookingDto & Problem>(this.ctx.post('/api/v1/bookings', { data: body }));
    }
    if (res.status === 201 && opts.register !== false) registerCleanup(this.user, res.body.bookingId);
    return res;
  }

  /** B4 (`{}` own, `{reason}` FM on behalf). Waits for write budget; retries once on 429. */
  async cancel(id: string, body: Record<string, unknown> = {}): Promise<Res<BookingDto & Problem>> {
    await reserveWrites(this.user);
    let res = await wrap<BookingDto & Problem>(this.ctx.post(`/api/v1/bookings/${id}/cancel`, { data: body }));
    if (res.status === 429) {
      await new Promise((r) => setTimeout(r, (Number(res.headers['retry-after'] ?? '60') + 1) * 1000));
      res = await wrap<BookingDto & Problem>(this.ctx.post(`/api/v1/bookings/${id}/cancel`, { data: body }));
    }
    return res;
  }

  /** Convenience: book a Vienna slot. */
  book(
    roomId: string,
    date: string,
    from: string,
    to: string,
    attendees = 1,
    title?: string,
    opts: { register?: boolean; reserved?: boolean } = {},
  ) {
    return this.create(
      {
        roomId,
        startUtc: utcOf(date, from),
        endUtc: utcOf(date, to),
        attendees,
        ...(title === undefined ? {} : { title }),
      },
      opts,
    );
  }
}

// ---------- cleanup registry ----------

const toCancel: { user: DemoUser; id: string }[] = [];

export function registerCleanup(user: DemoUser, id: string): void {
  if (!toCancel.some((c) => c.id === id)) toCancel.push({ user, id });
}

/** Cancels every registered booking that is still Confirmed and not started (owner cancels; no reason needed). */
export async function cleanupBookings(): Promise<string[]> {
  const log: string[] = [];
  const apis = new Map<string, Api>();
  try {
    while (toCancel.length > 0) {
      const { user, id } = toCancel.shift()!;
      let api = apis.get(user.key);
      if (!api) {
        api = await Api.as(user);
        apis.set(user.key, api);
      }
      const b = await api.get(id);
      if (b.status !== 200 || b.body.status !== 'Confirmed' || Date.parse(b.body.startUtc) <= Date.now()) continue;
      const r = await api.cancel(id);
      log.push(`${user.key} ${id} → ${r.status}`);
    }
  } finally {
    for (const a of apis.values()) await a.dispose();
  }
  return log;
}

/**
 * First weekday D in [today+fromOffset, today+14] on which none of `rooms` has an active booking (seen by Felix,
 * FacilityManager = all bookings) and none of the demo users has an own active booking. Keeps tests away from
 * demo bookings and from leftovers of an aborted earlier run.
 */
export async function findFreeDay(fromOffset: number, rooms: readonly string[] = Object.keys(SEED)): Promise<string> {
  const felix = await Api.as(FELIX);
  const people = await Promise.all([EMMA, BEN, FELIX].map((u) => Api.as(u)));
  try {
    const today = viennaToday();
    const mine = await Promise.all(people.map((p) => p.mineDefault()));
    for (const m of mine) expect(m.status, 'B2 for free-day search').toBe(200);
    const busyDays = new Set(
      mine
        .flatMap((m) => m.body as BookingDto[])
        .filter((b) => b.status === 'Confirmed' || b.status === 'CheckedIn')
        .map((b) => viennaToday(new Date(b.startUtc))),
    );
    for (let off = fromOffset; off <= 14; off++) {
      const date = addDays(today, off);
      if (!isWeekday(date) || busyDays.has(date)) continue;
      let free = true;
      for (const room of rooms) {
        const s = await felix.scheduleDay(room, date);
        expect(s.status, `R3 ${room} ${date}`).toBe(200);
        if ((s.body as { status: string }[]).some((i) => i.status === 'Confirmed' || i.status === 'CheckedIn')) {
          free = false;
          break;
        }
      }
      if (free) return date;
    }
    throw new Error(`No free weekday found from today+${fromOffset} to today+14`);
  } finally {
    await felix.dispose();
    for (const p of people) await p.dispose();
  }
}

/** Equality of two ProblemDetails ignoring traceId (SR-BKG "ProblemDetails equal"). */
export function problemKey(p: Problem): string {
  return JSON.stringify({ status: p.status, code: p.code, type: p.type, title: p.title, detail: p.detail });
}
