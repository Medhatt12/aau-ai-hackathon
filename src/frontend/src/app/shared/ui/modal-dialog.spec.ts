import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ModalDialog } from './modal-dialog';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ModalDialog],
  template: `
    <button type="button" id="trigger" (click)="open.set(true)">Open</button>
    @if (open()) {
      <app-modal-dialog labelledBy="t" (dismiss)="onDismiss()">
        <h2 id="t">Title</h2>
        <button type="button" id="inside">Inside</button>
      </app-modal-dialog>
    }
  `,
})
class Host {
  readonly open = signal(false);
  dismissCount = 0;
  ignore = false;
  onDismiss(): void {
    this.dismissCount++;
    if (this.ignore) return;
    this.open.set(false);
    document.getElementById('trigger')?.focus();
  }
}

describe('ModalDialog (UX-F2-02)', () => {
  async function setup() {
    TestBed.configureTestingModule({ imports: [Host] });
    const fixture = TestBed.createComponent(Host);
    document.body.appendChild(fixture.nativeElement as HTMLElement);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const trigger = el.querySelector<HTMLButtonElement>('#trigger')!;
    trigger.focus();
    trigger.click();
    fixture.detectChanges();
    await fixture.whenStable();
    return { fixture, el, host: fixture.componentInstance, trigger };
  }

  function esc(dialog: HTMLDialogElement): { keydownPrevented: boolean; cancelPrevented: boolean } {
    // Engines may deliver both the Escape keydown and the dialog `cancel` event for one key press.
    const keydown = new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true });
    dialog.dispatchEvent(keydown);
    const cancel = new Event('cancel', { cancelable: true });
    dialog.dispatchEvent(cancel);
    return { keydownPrevented: keydown.defaultPrevented, cancelPrevented: cancel.defaultPrevented };
  }

  afterEach(() => vi.useRealTimers());

  it('Esc (keydown + cancel) dismisses exactly once and focus returns to the trigger', async () => {
    const { fixture, el, host, trigger } = await setup();
    const dialog = el.querySelector('dialog')!;
    expect(dialog).not.toBeNull();

    const result = esc(dialog);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(result).toEqual({ keydownPrevented: true, cancelPrevented: true });
    expect(host.dismissCount).toBe(1);
    expect(el.querySelector('dialog')).toBeNull();
    expect(document.activeElement).toBe(trigger);
    fixture.destroy();
  });

  it('a later Esc is honoured again when the owner ignored the first (e.g. while submitting)', async () => {
    vi.useFakeTimers();
    const { fixture, el, host } = await setup();
    host.ignore = true;
    const dialog = el.querySelector('dialog')!;

    esc(dialog);
    expect(host.dismissCount).toBe(1);
    vi.advanceTimersByTime(0);

    host.ignore = false;
    esc(dialog);
    fixture.detectChanges();
    expect(host.dismissCount).toBe(2);
    expect(el.querySelector('dialog')).toBeNull();
    fixture.destroy();
  });
});
