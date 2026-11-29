import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { EvidenceBadge } from '../../shared/ui/evidence-badge';
import { Icon } from '../../shared/ui/icon';
import { EcoIcon } from './eco-icon';
import { ModeView } from './mode';

/**
 * ModeValue (design-system v1.5 §10.2, eco-mode spec §2): plain text with a leading icon — no border, no fill,
 * no status colour (UX-DEC-ITER04-1). Pending / unknown text is muted; Unconfirmed shows the alert icon in
 * `text-warning`. Optional EvidenceBadge (board) and "Reason: …" line (board). Not a live region.
 * Host is `display: contents` so the parts wrap inside the parent's flex container (`dd` / table cell).
 */
@Component({
  selector: 'app-mode-value',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [EcoIcon, Icon, EvidenceBadge],
  host: { class: 'contents' },
  template: `
    @let m = mode();
    <span
      class="inline-flex items-center gap-1 font-medium"
      [class.text-text-muted]="m.muted"
      [class.text-text]="!m.muted"
      data-testid="mode-text"
      [attr.data-mode-kind]="m.kind"
      [attr.data-mode-icon]="m.icon"
    >
      @switch (m.icon) {
        @case ('leaf') {
          <app-eco-icon name="leaf" />
        }
        @case ('thermometer') {
          <app-eco-icon name="thermometer" />
        }
        @case ('circle-alert') {
          <app-icon name="circle-alert" class="text-warning" />
        }
        @case ('circle-help') {
          <app-icon name="circle-help" />
        }
      }
      @if (m.kind === 'none') {
        <span aria-hidden="true">—</span><span class="sr-only">No indicator</span>
      } @else {
        {{ m.text }}
      }
    </span>
    @if (showEvidence() && m.evidence !== null) {
      <app-evidence-badge [evidence]="m.evidence" />
    }
    @if (showReason() && m.reason; as reason) {
      <span class="basis-full text-sm text-text-muted" data-testid="mode-reason">{{ reason }}</span>
    }
  `,
})
export class ModeValue {
  readonly mode = input.required<ModeView>();
  readonly showEvidence = input(false);
  readonly showReason = input(false);
}
