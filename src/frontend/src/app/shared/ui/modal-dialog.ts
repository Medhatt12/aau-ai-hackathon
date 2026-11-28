import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  input,
  output,
  viewChild,
} from '@angular/core';

/**
 * Native modal `<dialog>` (design-system Dialog; room-discovery v2 §5.2): `showModal()` makes the
 * background inert and puts the dialog in the top layer. The dialog is open while this component exists —
 * render it with `@if`. Esc / close requests are turned into `dismiss`; the owner decides whether to close
 * (e.g. ignored while submitting). `opened` fires after `showModal()` so the owner can set initial focus.
 * Desktop: centred, max-w 448 px. Below `sm`: bottom sheet (full width, rounded top, max-h 90dvh, scrolls
 * inside). Motion and backdrop live in styles.css (`.sp-dialog`) — no inline styles (CSP).
 */
@Component({
  selector: 'app-modal-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dialog
      #dialog
      class="sp-dialog m-auto max-h-[90dvh] w-full max-w-md overflow-y-auto rounded-lg bg-surface text-text shadow-lg max-sm:mb-0 max-sm:max-w-none max-sm:rounded-b-none"
      [attr.aria-labelledby]="labelledBy()"
      [attr.aria-describedby]="describedBy()"
      [attr.data-testid]="testId()"
      (cancel)="onCancel($event)"
      (keydown.escape)="onCancel($event)"
    >
      <ng-content />
    </dialog>
  `,
})
export class ModalDialog {
  readonly labelledBy = input.required<string>();
  readonly describedBy = input<string | null>(null);
  readonly testId = input<string | null>(null);
  readonly dismiss = output<void>();
  readonly opened = output<void>();

  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private dismissing = false;
  private resetTimer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    afterNextRender(() => {
      const el = this.dialog().nativeElement;
      if (typeof el.showModal === 'function') {
        if (!el.open) el.showModal();
      } else {
        // Environments without HTMLDialogElement support (e.g. jsdom in unit tests).
        el.setAttribute('open', '');
      }
      this.opened.emit();
    });
    inject(DestroyRef).onDestroy(() => {
      clearTimeout(this.resetTimer);
      const el = this.dialog().nativeElement;
      if (el.open && typeof el.close === 'function') el.close();
    });
  }

  protected onCancel(event: Event): void {
    event.preventDefault();
    // One Esc can produce both `keydown` (Escape) and the dialog `cancel` event in the same task. Emit
    // `dismiss` once per user request (UX-F2-02); the guard resets after the task so a later Esc (e.g. after
    // the owner ignored one while submitting) is honoured again.
    if (this.dismissing) return;
    this.dismissing = true;
    this.resetTimer = setTimeout(() => (this.dismissing = false));
    this.dismiss.emit();
  }
}
