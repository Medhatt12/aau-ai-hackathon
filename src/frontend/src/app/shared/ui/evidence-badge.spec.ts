import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { EvidenceBadge } from './evidence-badge';

@Component({
  imports: [EvidenceBadge],
  template: `<app-evidence-badge [evidence]="value()" />`,
})
class Host {
  readonly value = signal<string | null | undefined>(null);
}

describe('EvidenceBadge', () => {
  it.each([
    ['SIMULATED', 'SIMULATED'],
    ['HW-REMOTE', 'HW-REMOTE'],
    ['HW-PHYSICAL', 'HW-PHYSICAL'],
    [null, 'Source unknown'],
    [undefined, 'Source unknown'],
    ['hw-physical', 'Source unknown'],
    ['REAL', 'Source unknown'],
  ])('%s → text "%s" (never colour-only, never upgraded)', async (input, expected) => {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.value.set(input);
    await fixture.whenStable();
    const badge = (fixture.nativeElement as HTMLElement).querySelector('[data-testid="evidence-badge"]');
    expect(badge?.textContent?.trim()).toBe(expected);
    expect(badge?.querySelector('app-icon')?.getAttribute('aria-hidden')).toBe('true');
  });
});
