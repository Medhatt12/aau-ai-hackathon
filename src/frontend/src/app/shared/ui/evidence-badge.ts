import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { Icon, IconName } from './icon';

type Variant = { readonly label: string; readonly icon: IconName; readonly classes: string };

const BASE =
  'inline-flex min-h-6 items-center gap-1 rounded-full px-2 text-xs font-medium uppercase tracking-[0.04em] whitespace-nowrap';

const VARIANTS: Readonly<Record<'SIMULATED' | 'HW-REMOTE' | 'HW-PHYSICAL' | 'unknown', Variant>> = {
  SIMULATED: { label: 'SIMULATED', icon: 'flask-conical', classes: 'bg-sim text-on-sim border-2 border-sim' },
  'HW-REMOTE': {
    label: 'HW-REMOTE',
    icon: 'radio-tower',
    classes: 'bg-surface text-text border-2 border-border-strong',
  },
  'HW-PHYSICAL': { label: 'HW-PHYSICAL', icon: 'cpu', classes: 'bg-surface text-text border-2 border-border-strong' },
  unknown: {
    label: 'Source unknown',
    icon: 'circle-help',
    classes: 'bg-surface text-text border-2 border-dashed border-border-strong',
  },
};

/**
 * EvidenceBadge (= design-system SimulatedBadge, BR-018). The text label is always the content;
 * the icon and shape are secondary cues. Input is mapped verbatim; anything unrecognised or missing
 * becomes "Source unknown" — never upgraded to an HW-* class.
 */
@Component({
  selector: 'app-evidence-badge',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  template: `
    <span [class]="classes()" data-testid="evidence-badge">
      <app-icon [name]="variant().icon" [size]="12" />{{ variant().label }}
    </span>
  `,
})
export class EvidenceBadge {
  readonly evidence = input<string | null | undefined>(null);

  protected readonly variant = computed<Variant>(() => {
    const value = this.evidence();
    return value === 'SIMULATED' || value === 'HW-REMOTE' || value === 'HW-PHYSICAL'
      ? VARIANTS[value]
      : VARIANTS.unknown;
  });

  protected readonly classes = computed(() => `${BASE} ${this.variant().classes}`);
}

/** Below 360 px: tighter padding/gap/tracking so the pill fits the 320 px nav row (DEF-004). */
const COMPACT = 'max-[359px]:gap-0.5 max-[359px]:px-1.5 max-[359px]:tracking-normal';

/**
 * "Simulation active" header pill — same look as the SIMULATED badge, static text (not a button).
 * DEF-004: below 360 px it renders compact — visible text "Simulated" via CSS generated content on an
 * aria-hidden element, with the full "Simulation active" kept as visually hidden text. The DOM text
 * and the accessible name therefore stay exactly "Simulation active" at every width.
 */
@Component({
  selector: 'app-simulation-pill',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  template: `
    <span [class]="classes" data-testid="simulation-pill">
      <app-icon name="flask-conical" [size]="12" /><span
        aria-hidden="true"
        class="max-[359px]:before:content-['Simulated']"
        data-testid="simulation-pill-compact"
      ></span
      ><span class="max-[359px]:sr-only" data-testid="simulation-pill-label">Simulation active</span>
    </span>
  `,
})
export class SimulationPill {
  protected readonly classes = `${BASE} ${VARIANTS.SIMULATED.classes} ${COMPACT}`;
}
