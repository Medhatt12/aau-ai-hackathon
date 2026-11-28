import { computed, Injectable, Signal, signal } from '@angular/core';

/**
 * Drives the header "Simulation active" pill: shown while at least one visible item is SIMULATED.
 * Pages register a signal source while they are displayed and unregister on destroy.
 */
@Injectable({ providedIn: 'root' })
export class SimulationIndicator {
  private readonly sources = signal<readonly Signal<boolean>[]>([]);

  readonly active = computed(() => this.sources().some((source) => source()));

  register(source: Signal<boolean>): () => void {
    this.sources.update((list) => [...list, source]);
    return () => this.sources.update((list) => list.filter((s) => s !== source));
  }
}
