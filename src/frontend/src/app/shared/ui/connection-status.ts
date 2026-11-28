import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { DeviceConnection } from '../../contracts/rest-spacepulse-api-v1';
import { Icon, IconName } from './icon';

const DISPLAY: Readonly<Record<DeviceConnection, { icon: IconName; classes: string }>> = {
  Online: { icon: 'wifi', classes: 'text-success' },
  Offline: { icon: 'wifi-off', classes: 'text-danger' },
  Unknown: { icon: 'circle-help', classes: 'text-text-muted' },
};

/**
 * Device ConnectionStatus: icon + text, never colour-only. Any value other than the contract's
 * `Online`/`Offline` is shown as Unknown (Unknown is never displayed as Online).
 */
@Component({
  selector: 'app-connection-status',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  template: `
    <span class="inline-flex flex-col">
      <span [class]="'inline-flex items-center gap-1 font-medium ' + display().classes" data-testid="connection-status">
        <app-icon [name]="display().icon" />{{ label() }}
      </span>
      @if (secondary(); as text) {
        <span class="text-sm text-text-muted">{{ text }}</span>
      }
    </span>
  `,
})
export class ConnectionStatus {
  readonly connection = input<string | null | undefined>(null);
  readonly secondary = input<string | null>(null);

  protected readonly label = computed<DeviceConnection>(() => {
    const value = this.connection();
    return value === 'Online' || value === 'Offline' ? value : 'Unknown';
  });
  protected readonly display = computed(() => DISPLAY[this.label()]);
}
