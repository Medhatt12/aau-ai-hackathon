import { Room, SustainabilityToday } from '../../contracts/rest-spacepulse-api-v1';
import { ecoTimersAssumption, isEcoTimers } from '../../core/settings/eco-timers.service';
import { formatConfigured, formatDuration, formatFixed2 } from '../../shared/time/format';
import { orgTimeZone, zonedParts } from '../../shared/time/org-time';
import { deriveMode, ModeView } from '../live/mode';

// ---------------------------------------------------------------------------------------------------------------
// Sustainability dashboard view (eco-mode-and-sustainability-dashboard.md §8–§11, US-023). Pure functions over the
// E1 `SustainabilityToday` payload. Numbers arrive unrounded and are rounded for display only (§9); a missing /
// non-finite value reads "Not available" — never 0 (UX-DEC-ITER04-8).
// ---------------------------------------------------------------------------------------------------------------

/** Auto-refresh period (US-023-AC8: ≤ 30 s). */
export const REFRESH_INTERVAL_MS = 30_000;
export const NOT_AVAILABLE = 'Not available';
export const FIGURE_NOT_AVAILABLE = 'Figure not available.';
export const NO_EMISSION_FACTOR = 'No emission factor configured.';
export const SIMULATED_NOTICE_REST =
  ' data — rooms and indicators are simulated; figures are estimates, not measurements.';
export const ROOM_HOURS_ASSUMPTION =
  'Room-hours recovered: original booking end − release time, for bookings auto-released or released early today';

export interface SustainabilityRow {
  readonly roomId: string;
  readonly name: string;
  readonly mode: ModeView;
  readonly ecoHours: string | null;
  readonly powerDelta: string | null;
  readonly kwh: string | null;
}

export interface SustainabilityView {
  readonly asOfIso: string;
  /** "14:32:05" in the response's org time zone. */
  readonly asOfText: string;
  /** "00:00" — local start of the period. */
  readonly periodStartText: string;
  readonly timeZone: string;
  /** Rounded display strings ("5.00") or `null` ⇒ "Not available". */
  readonly kwh: string | null;
  readonly co2e: string | null;
  readonly ecoHours: string | null;
  readonly recoveredHours: string | null;
  /** "3 bookings released today" / "1 booking released today" or `null`. */
  readonly releasedText: string | null;
  /** "0.2" or `null` (not configured). */
  readonly emissionFactor: string | null;
  readonly roomCount: number;
  /** "6 rooms" / "1 room". */
  readonly roomsLabel: string;
  /** Distinct evidence classes of the listed rooms (badges on Eco time / room-hours tiles). */
  readonly evidence: readonly string[];
  /** Every listed room is SIMULATED (section heading wording). */
  readonly allSimulated: boolean;
  /** Empty note only when total confirmed Eco time is 0 (AC7). */
  readonly showEmptyNote: boolean;
  /** "Rooms switch to Eco after 1 min vacant …" or `null` when the timers are unavailable. */
  readonly emptyNoteHint: string | null;
  readonly assumptions: readonly string[];
  readonly rows: readonly SustainabilityRow[];
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function finite(value: unknown): number | null {
  return typeof value === 'number' && Number.isFinite(value) ? value : null;
}

/** Minimal shape check of E1; anything else is treated as a load error (never rendered as zeros). */
export function isSustainabilityToday(value: unknown): value is SustainabilityToday {
  return (
    isObject(value) &&
    typeof value['asOfUtc'] === 'string' &&
    !Number.isNaN(Date.parse(value['asOfUtc'])) &&
    Array.isArray(value['rooms'])
  );
}

function validZone(timeZone: unknown): string {
  if (typeof timeZone === 'string' && timeZone) {
    try {
      new Intl.DateTimeFormat('en-US', { timeZone }).format(0);
      return timeZone;
    } catch {
      // fall through
    }
  }
  return orgTimeZone();
}

const pad = (n: number): string => n.toString().padStart(2, '0');

function clock(iso: string, timeZone: string, seconds: boolean): string {
  const p = zonedParts(new Date(iso), timeZone);
  return seconds ? `${pad(p.hour)}:${pad(p.minute)}:${pad(p.second)}` : `${pad(p.hour)}:${pad(p.minute)}`;
}

/** "Figures updated as of 14:32:05." etc. use the as-of time of the response (org time, not the client clock). */
export function deriveSustainability(data: SustainabilityToday): SustainabilityView {
  const timeZone = validZone(data.timeZone);
  const rooms = [...data.rooms].filter(isObject).sort((a, b) => String(a.name).localeCompare(String(b.name)));
  const roomCount = rooms.length;
  const roomsLabel = `${roomCount} ${roomCount === 1 ? 'room' : 'rooms'}`;

  const recovered = isObject(data.roomHoursRecovered) ? data.roomHoursRecovered : null;
  const released = finite(recovered?.releasedBookings);
  const releasedText =
    released === null ? null : `${Math.round(released)} ${Math.round(released) === 1 ? 'booking' : 'bookings'} released today`;

  const emissionFactor = formatConfigured(finite(data.emissionFactorKgPerKwh));
  const ecoHoursRaw = finite(data.ecoHours);

  const timers = isEcoTimers(data.ecoTimers) ? data.ecoTimers : null;

  const topLevelEvidence = Array.isArray(data.evidenceClasses)
    ? data.evidenceClasses.filter((e): e is string => typeof e === 'string')
    : [];
  // UX-I4-05: no top-level evidence classes ⇒ fall back to the per-room evidence classes.
  const evidence = [
    ...new Set(
      topLevelEvidence.length > 0
        ? topLevelEvidence
        : rooms.map((r) => r.evidenceClass).filter((e): e is NonNullable<typeof e> => typeof e === 'string'),
    ),
  ] as string[];

  const assumptions: string[] = [`Period: Today since ${periodStart(data, timeZone)} (${timeZone})`];
  const delta = powerDeltaAssumption(data);
  if (delta) assumptions.push(delta);
  if (emissionFactor !== null) {
    assumptions.push(`Emission factor: ${emissionFactor} kg CO2e/kWh (configured assumption)`);
  }
  if (timers) assumptions.push(ecoTimersAssumption(timers));
  assumptions.push(ROOM_HOURS_ASSUMPTION);

  return {
    asOfIso: data.asOfUtc,
    asOfText: clock(data.asOfUtc, timeZone, true),
    periodStartText: periodStart(data, timeZone),
    timeZone,
    kwh: formatFixed2(finite(data.estimatedKwh)),
    co2e: emissionFactor === null ? null : formatFixed2(finite(data.estimatedCo2eKg)),
    ecoHours: formatFixed2(ecoHoursRaw),
    recoveredHours: formatFixed2(finite(recovered?.hours)),
    releasedText,
    emissionFactor,
    roomCount,
    roomsLabel,
    evidence,
    allSimulated: rooms.every((r) => r.evidenceClass === 'SIMULATED'),
    showEmptyNote: ecoHoursRaw === 0,
    emptyNoteHint: timers
      ? `Rooms switch to Eco after ${formatDuration(timers.ecoVacantDelaySeconds)} vacant with no booking in progress or starting soon.`
      : null,
    assumptions,
    rows: rooms.map((r) => ({
      roomId: String(r.roomId),
      name: String(r.name),
      mode: deriveMode(r.energy, {
        hasDevice: true,
        ecoVacantDelaySeconds: null,
        fallbackEvidence: typeof r.evidenceClass === 'string' ? r.evidenceClass : null,
      }),
      ecoHours: formatFixed2(finite(r.ecoHours)),
      powerDelta: formatConfigured(finite(r.powerDeltaKw)),
      kwh: formatFixed2(finite(r.estimatedKwh)),
    })),
  };
}

function periodStart(data: SustainabilityToday, timeZone: string): string {
  const start = data.periodStartUtc;
  return typeof start === 'string' && !Number.isNaN(Date.parse(start)) ? clock(start, timeZone, false) : '00:00';
}

/** "Power delta: 0.5 kW per room (configured assumption)" or the mixed-config range variant (§11). */
function powerDeltaAssumption(data: SustainabilityToday): string | null {
  const perRoom = data.rooms.map((r) => finite(isObject(r) ? r.powerDeltaKw : null)).filter((v): v is number => v !== null);
  if (perRoom.length > 0) {
    const min = Math.min(...perRoom);
    const max = Math.max(...perRoom);
    if (min !== max) {
      return `Power delta: ${formatConfigured(min)}–${formatConfigured(max)} kW per room (configured assumption; see table)`;
    }
    return `Power delta: ${formatConfigured(min)} kW per room (configured assumption)`;
  }
  const fallback = formatConfigured(finite(data.powerDeltaKw));
  return fallback === null ? null : `Power delta: ${fallback} kW per room (configured assumption)`;
}

/** Rooms of R1 that are not listed on E1 (no indicator device): "Atlas: no sensor — never switched to Eco". */
export function noIndicatorNotes(allRooms: readonly Room[] | null, data: SustainabilityToday): string[] {
  if (!allRooms) return [];
  const listed = new Set(data.rooms.map((r) => r.roomId));
  return allRooms
    .filter((r) => !listed.has(r.roomId))
    .map((r) => r.name)
    .sort((a, b) => a.localeCompare(b))
    .map((name) => `${name}: no sensor — never switched to Eco`);
}
