/**
 * Button class sets (design-system §10 Button: primary / secondary / ghost / danger; sizes sm 32, md 40, lg 48).
 * Mobile primary actions are ≥ 44 px; `aria-disabled` is used instead of `disabled` where focus must be kept.
 * Both native `disabled` and `aria-disabled` look disabled (UX-F2-01): reduced opacity, not-allowed cursor and
 * no hover change (hover colours are gated by `not-disabled:not-aria-disabled:`).
 */
const BASE =
  'inline-flex items-center justify-center gap-2 rounded-md px-4 font-medium whitespace-nowrap aria-disabled:cursor-not-allowed aria-disabled:opacity-60 disabled:cursor-not-allowed disabled:opacity-60';

export const BTN_PRIMARY = `${BASE} bg-primary text-on-primary not-disabled:not-aria-disabled:hover:bg-primary-hover`;
export const BTN_SECONDARY = `${BASE} border border-border-strong bg-surface text-text not-disabled:not-aria-disabled:hover:bg-surface-muted`;
export const BTN_DANGER = `${BASE} bg-danger text-on-danger`;
/** Secondary button with a danger-coloured verb label (Cancel booking on cards/rows). */
export const BTN_SECONDARY_DANGER = `${BASE} border border-border-strong bg-surface text-danger not-disabled:not-aria-disabled:hover:bg-surface-muted`;
export const BTN_GHOST = `${BASE} text-text not-disabled:not-aria-disabled:hover:bg-surface-muted`;

/** Stacked full-width 48 px below `sm`, md 40 from `sm` (dialog footers). */
export const DIALOG_BTN_SIZE = 'min-h-12 w-full sm:min-h-10 sm:w-auto';

export const LINK =
  'font-medium text-primary underline underline-offset-4 hover:text-primary-hover';

export const INPUT =
  'block h-11 w-full rounded-md border border-border-strong bg-surface px-3 text-base text-text aria-[invalid=true]:border-2 aria-[invalid=true]:border-danger';
