import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { PageAlert } from './page-alert';

@Component({
  imports: [PageAlert],
  template: `<app-page-alert message="Rooms couldn't be loaded." actionLabel="Try again" [announceSeq]="seq()" />`,
})
class Host {
  readonly seq = signal<number | null>(null);
}

describe('PageAlert (UX-04)', () => {
  let fixture: ComponentFixture<Host>;
  let el: HTMLElement;

  beforeEach(async () => {
    fixture = TestBed.createComponent(Host);
    el = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => fixture.destroy());

  it('initial load / background refresh errors render static text without a live role', () => {
    expect(el.querySelector('[data-testid="page-alert-message"]')?.textContent?.trim()).toBe(
      "Rooms couldn't be loaded.",
    );
    expect(el.querySelector('[role="alert"]')).toBeNull();
  });

  it('errors from a user action render role="alert"; a new sequence re-creates only the message', async () => {
    const button = el.querySelector('button');
    fixture.componentInstance.seq.set(1);
    await fixture.whenStable();
    const first = el.querySelector('[role="alert"]');
    expect(first?.textContent?.trim()).toBe("Rooms couldn't be loaded.");

    fixture.componentInstance.seq.set(2);
    await fixture.whenStable();
    const second = el.querySelector('[role="alert"]');
    expect(second).not.toBeNull();
    expect(second).not.toBe(first); // re-inserted → announced again
    expect(el.querySelectorAll('[role="alert"]').length).toBe(1);
    expect(el.querySelector('button')).toBe(button); // action button stays (focus is kept)
  });
});
