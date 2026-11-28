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
