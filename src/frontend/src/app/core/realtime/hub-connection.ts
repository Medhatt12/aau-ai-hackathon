import { InjectionToken } from '@angular/core';
import {
  HUB_KEEP_ALIVE_MS,
  HUB_SERVER_TIMEOUT_MS,
  ROOM_STATUS_HUB_PATH,
} from '../../contracts/signalr-room-status-v1';

/** The subset of `@microsoft/signalr` `HubConnection` the SPA uses (lets tests substitute a fake). */
export interface HubConnectionLike {
  start(): Promise<void>;
  stop(): Promise<void>;
  on(methodName: string, handler: (...args: unknown[]) => void): void;
  onclose(callback: (error?: Error) => void): void;
  onreconnecting(callback: (error?: Error) => void): void;
  onreconnected(callback: (connectionId?: string) => void): void;
}

export type HubConnectionFactory = (hooks?: HubConnectionHooks) => Promise<HubConnectionLike>;

export interface HubConnectionHooks {
  /**
   * Called by the automatic-reconnect policy before each reconnect attempt with the number of attempts that
   * already failed in this reconnect cycle (`0` = first attempt after the drop; `n ≥ 1` = n attempts failed).
   * The library emits no event for individual failed reconnect attempts, so this is the only signal.
   */
  readonly onReconnectRetry?: (previousRetryCount: number) => void;
}

/**
 * Reconnect delays (feat-003-004 design §6.4.2): 0, 2, 5, 10 s, then every 10 s — forever (contract C1:
 * "reconnect indefinitely, back-off capped at 10 s"). Also used for the restart loop after `onclose` / a failed
 * initial start.
 */
export const RECONNECT_DELAYS_MS: readonly number[] = [0, 2_000, 5_000, 10_000];

export function reconnectDelay(previousRetryCount: number): number {
  return RECONNECT_DELAYS_MS[Math.min(previousRetryCount, RECONNECT_DELAYS_MS.length - 1)];
}

/**
 * Builds the real connection: same-origin `/hubs/v1/room-status`, WebSockets only with `skipNegotiation`
 * (ADR-0005 amendment — the server rejects other transports), server timeout 10 s, keep-alive 5 s, infinite
 * automatic reconnect. The library is loaded lazily so it stays out of the initial bundle.
 */
export async function createRoomStatusConnection(hooks?: HubConnectionHooks): Promise<HubConnectionLike> {
  const signalR = await import('@microsoft/signalr');
  return new signalR.HubConnectionBuilder()
    .withUrl(ROOM_STATUS_HUB_PATH, {
      skipNegotiation: true,
      transport: signalR.HttpTransportType.WebSockets,
    })
    .withAutomaticReconnect({
      nextRetryDelayInMilliseconds: (ctx) => {
        hooks?.onReconnectRetry?.(ctx.previousRetryCount);
        return reconnectDelay(ctx.previousRetryCount);
      },
    })
    .withServerTimeout(HUB_SERVER_TIMEOUT_MS)
    .withKeepAliveInterval(HUB_KEEP_ALIVE_MS)
    // Unknown server methods are logged by the library at Warning; they are expected (C6) — log errors only.
    .configureLogging(signalR.LogLevel.Error)
    .build();
}

export const HUB_CONNECTION_FACTORY = new InjectionToken<HubConnectionFactory>('HUB_CONNECTION_FACTORY', {
  providedIn: 'root',
  factory: () => createRoomStatusConnection,
});
