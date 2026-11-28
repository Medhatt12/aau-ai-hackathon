import { afterNextRender, Directive, ElementRef, inject } from '@angular/core';

/**
 * Page heading focus target. Applied to every page `h1`: makes it programmatically focusable and
 * focuses it after the first render (spec: "every route change → focus the page h1").
 */
@Directive({
  selector: 'h1[appPageHeading]',
  host: { tabindex: '-1', class: 'w-fit' },
})
export class PageHeading {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  constructor() {
    afterNextRender(() => this.host.nativeElement.focus());
  }
}
