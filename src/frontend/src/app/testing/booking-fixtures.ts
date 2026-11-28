import { Booking, Room, ScheduleItem } from '../contracts/rest-spacepulse-api-v1';

/** Seed rooms — docs/architecture/seed-data.md §2. */
export const SEED_ROOMS: Room[] = [
  { roomId: 'orion', name: 'Orion', capacity: 6, equipment: ['display'] },
  { roomId: 'vega', name: 'Vega', capacity: 4, equipment: [] },
  { roomId: 'lyra', name: 'Lyra', capacity: 12, equipment: ['display', 'video-conference'] },
  { roomId: 'nova', name: 'Nova', capacity: 2, equipment: [] },
  { roomId: 'polaris', name: 'Polaris', capacity: 8, equipment: ['display', 'whiteboard'] },
  { roomId: 'cygnus', name: 'Cygnus', capacity: 10, equipment: ['display', 'video-conference', 'whiteboard'] },
  { roomId: 'atlas', name: 'Atlas', capacity: 4, equipment: ['whiteboard'] },
];

export function room(roomId: string): Room {
  const found = SEED_ROOMS.find((r) => r.roomId === roomId);
  if (!found) throw new Error(roomId);
  return found;
}

/** Contract-shaped `Booking` (ITER-01 null-emission rules). */
export function booking(partial: Partial<Booking> & Pick<Booking, 'bookingId' | 'startUtc' | 'endUtc'>): Booking {
  return {
    roomId: 'vega',
    effectiveEndUtc: partial.endUtc,
    attendees: 4,
    title: null,
    status: 'Confirmed',
    flags: [],
    checkIn: null,
    ghost: null,
    checkInWindow: { opensAtUtc: partial.startUtc, graceExpiresAtUtc: partial.startUtc },
    releaseRewardEligible: null,
    cancelReason: null,
    createdAtUtc: '2026-11-28T08:00:00Z',
    ...partial,
  };
}

export function scheduleItem(partial: Partial<ScheduleItem> & Pick<ScheduleItem, 'startUtc' | 'endUtc'>): ScheduleItem {
  return { status: 'Confirmed', isOwn: false, ...partial };
}

/** HTML/script payload used by the SR-BKG-14 "renders as text" specs. */
export const HTML_PAYLOAD = '<img src=x onerror="alert(1)"><b>Sprint</b>';
