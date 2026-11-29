const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

const pad = (n: number): string => n.toString().padStart(2, '0');

/** 24 h local clock "14:02". */
export function formatClock(date: Date): string {
  return `${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

function isSameLocalDay(a: Date, b: Date): boolean {
  return (
    a.getFullYear() === b.getFullYear() && a.getMonth() === b.getMonth() && a.getDate() === b.getDate()
  );
}

/**
 * Eco timer durations (eco-mode spec §3.4): whole minutes → "{n} min" (60 → "1 min"), otherwise "{n} s".
 * Same formatter on the board and the dashboard.
 */
export function formatDuration(seconds: number): string {
  return seconds % 60 === 0 ? `${seconds / 60} min` : `${seconds} s`;
}

/**
 * Display rounding for hours / kWh / CO2e (eco-mode spec §9): exactly 2 decimals, `.` separator, rounded half
 * away from zero from the unrounded backend value (5 → "5.00", 1.005 → "1.01", -1.005 → "-1.01").
 * Never "-0.00"; `null` for missing / non-finite input (caller renders "Not available", never 0).
 */
export function formatFixed2(value: number | null | undefined): string | null {
  if (typeof value !== 'number' || !Number.isFinite(value)) return null;
  const magnitude = Math.abs(value);
  // toPrecision(12) strips binary noise (1.005 is stored as 1.00499999…) before scaling by 100.
  const cleaned = Number(magnitude.toPrecision(12));
  const cents = Math.round(cleaned * 100 + 1e-9);
  const text = (cents / 100).toFixed(2);
  return value < 0 && cents !== 0 ? `-${text}` : text;
}

/**
 * Configured inputs (power delta, emission factor; eco-mode spec §9): as configured, max 3 decimals, no trailing
 * zeros ("0.5", "0.2", "1"). `null` for missing / non-finite input.
 */
export function formatConfigured(value: number | null | undefined): string | null {
  if (typeof value !== 'number' || !Number.isFinite(value)) return null;
  const rounded = Number(value.toFixed(3));
  return (Object.is(rounded, -0) ? 0 : rounded).toString();
}

/**
 * LastSeen display (spec "Behaviour rules"): < 5 s "just now"; < 60 s "5 s ago" in 5 s steps;
 * < 60 min "3 min ago"; same day "14:02"; older "26 Nov 14:02"; missing "Never".
 * Age is computed from the client clock; negative ages (clock skew) clamp to "just now".
 */
export function formatLastSeen(iso: string | null | undefined, now: Date): string {
  if (!iso) return 'Never';
  const seen = new Date(iso);
  const time = seen.getTime();
  if (Number.isNaN(time)) return 'Never';
  const ageSeconds = Math.floor((now.getTime() - time) / 1000);
  if (ageSeconds < 5) return 'just now';
  if (ageSeconds < 60) return `${Math.floor(ageSeconds / 5) * 5} s ago`;
  if (ageSeconds < 3600) return `${Math.floor(ageSeconds / 60)} min ago`;
  if (isSameLocalDay(seen, now)) return formatClock(seen);
  return `${seen.getDate()} ${MONTHS[seen.getMonth()]} ${formatClock(seen)}`;
}
