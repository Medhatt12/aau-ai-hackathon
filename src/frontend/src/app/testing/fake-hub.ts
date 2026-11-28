import { inject, Injectable, Provider } from '@angular/core';
import { HUB_CONNECTION_FACTORY, HubConnectionHooks, HubConnectionLike } from '../core/realtime/hub-connection';

type Handler = (...args: unknown[]) => void;

/** Test double for `@microsoft/signalr` `HubConnection`; the test drives connect / drop / reconnect / messages. */
export class FakeHubConnection implements HubConnectionLike {
  private readonly handlers = new Map<string, Handler>();
  private readonly closeCallbacks: ((error?: Error) => void)[] = [];
  private readonly reconnectingCallbacks: ((error?: Error) => void)[] = [];
  private readonly reconnectedCallbacks: ((id?: string) => void)[] = [];
  private pendingStart: { resolve: () => void; reject: (e: Error) => void } | null = null;
  startCalls = 0;
  stopCalls = 0;

  private readonly hooks: HubConnectionHooks | undefined;

  constructor(hooks?: HubConnectionHooks) {
    this.hooks = hooks;
  }
  start(): Promise<void> {
    this.startCalls++;
    return new Promise<void>((resolve, reject) => (this.pendingStart = { resolve, reject }));
  }

  stop(): Promise<void> {
    this.stopCalls++;
    return Promise.resolve();
  }

  on(methodName: string, handler: Handler): void {
    this.handlers.set(methodName, handler);
  }

  onclose(callback: (error?: Error) => void): void {
    this.closeCallbacks.push(callback);
  }

  onreconnecting(callback: (error?: Error) => void): void {
    this.reconnectingCallbacks.push(callback);
  }

  onreconnected(callback: (id?: string) => void): void {
    this.reconnectedCallbacks.push(callback);
  }

  // ---- test controls ----

  get hasPendingStart(): boolean {
    return this.pendingStart !== null;
  }

  async completeStart(): Promise<void> {
    const pending = this.pendingStart;
    if (!pending) throw new Error('no pending start()');
    this.pendingStart = null;
    pending.resolve();
    await flushMicrotasks();
  }

  async failStart(): Promise<void> {
    const pending = this.pendingStart;
    if (!pending) throw new Error('no pending start()');
    this.pendingStart = null;
    pending.reject(new Error('WebSocket failed to connect'));
    await flushMicrotasks();
  }

  /** Server → client message (unknown method names are ignored like the real client). */
  emit(methodName: string, payload: unknown): void {
    this.handlers.get(methodName)?.(payload);
  }

  /** Transport lost; automatic reconnect starts. */
  drop(): void {
    for (const cb of this.reconnectingCallbacks) cb(new Error('connection lost'));
  }

  reconnect(): void {
    for (const cb of this.reconnectedCallbacks) cb('connection-2');
  }

  /** The automatic-reconnect policy is asked for the next delay after `previousRetryCount` failed attempts. */
  retry(previousRetryCount: number): void {
    this.hooks?.onReconnectRetry?.(previousRetryCount);
  }

  close(): void {
    for (const cb of this.closeCallbacks) cb(new Error('closed'));
  }
}

/** Collects every connection the app created. */
@Injectable({ providedIn: 'root' })
export class FakeHub {
  readonly connections: FakeHubConnection[] = [];

  get current(): FakeHubConnection {
    const last = this.connections.at(-1);
    if (!last) throw new Error('no hub connection was created');
    return last;
  }
}

export function provideFakeHub(): Provider {
  return {
    provide: HUB_CONNECTION_FACTORY,
    useFactory: () => {
      const registry = inject(FakeHub);
      return (hooks?: HubConnectionHooks) => {
        const connection = new FakeHubConnection(hooks);
        registry.connections.push(connection);
        return Promise.resolve(connection);
      };
    },
  };
}

export async function flushMicrotasks(times = 5): Promise<void> {
  for (let i = 0; i < times; i++) await Promise.resolve();
}
