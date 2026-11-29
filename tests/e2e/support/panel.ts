import { request, type APIRequestContext } from '@playwright/test';

/**
 * Simulator control panel (FEAT-014, src/simulator/README.md "Manual mode"): http://127.0.0.1:8090.
 * Request hygiene: Host must be 127.0.0.1:8090 / localhost:8090; POST needs Content-Type JSON, exact Origin and
 * Content-Length (Playwright sets it for `data`). Only the documented keys are sent.
 */
export const PANEL_URL = process.env.SPACEPULSE_PANEL_URL ?? 'http://127.0.0.1:8090';

export const DEVICE_ROOMS = ['orion', 'vega', 'lyra', 'nova', 'polaris', 'cygnus'] as const;
export type DeviceRoom = (typeof DEVICE_ROOMS)[number];
export const ROOM_NAME: Readonly<Record<DeviceRoom | 'atlas', string>> = {
  orion: 'Orion',
  vega: 'Vega',
  lyra: 'Lyra',
  nova: 'Nova',
  polaris: 'Polaris',
  cygnus: 'Cygnus',
  atlas: 'Atlas',
};

export interface PanelUpdate {
  readonly source?: 'manual' | 'camera';
  readonly occupancy?: 'occupied' | 'vacant' | 'unknown';
  readonly noiseEnabled?: boolean;
  readonly device?: 'online' | 'offline_graceful' | 'offline_silent';
}

export interface PanelRoom {
  readonly roomId: string;
  readonly deviceId: string;
  readonly occupancy: string;
  readonly device: string;
  readonly indicator?: string;
}

export class Panel {
  private constructor(private readonly ctx: APIRequestContext) {}

  static async open(): Promise<Panel> {
    return new Panel(
      await request.newContext({
        baseURL: PANEL_URL,
        extraHTTPHeaders: { Origin: PANEL_URL, 'Content-Type': 'application/json' },
      }),
    );
  }

  async rooms(): Promise<PanelRoom[]> {
    const res = await this.ctx.get('/api/rooms');
    if (res.status() !== 200) throw new Error(`panel GET /api/rooms → ${res.status()}`);
    return ((await res.json()) as { rooms: PanelRoom[] }).rooms;
  }

  async room(id: DeviceRoom): Promise<PanelRoom> {
    const r = (await this.rooms()).find((x) => x.roomId === id);
    if (!r) throw new Error(`panel: room ${id} not found`);
    return r;
  }

  async set(id: DeviceRoom, update: PanelUpdate): Promise<void> {
    const res = await this.ctx.post(`/api/rooms/${id}`, { data: update });
    if (res.status() !== 200) throw new Error(`panel POST /api/rooms/${id} ${JSON.stringify(update)} → ${res.status()}`);
  }

  /** Demo baseline: every device room manual, Vacant, Online. */
  async resetAll(): Promise<void> {
    for (const id of DEVICE_ROOMS) {
      const r = await this.room(id);
      if (r.device !== 'online') await this.set(id, { device: 'online' });
      if (r.occupancy !== 'vacant') await this.set(id, { source: 'manual', occupancy: 'vacant' });
    }
  }

  async dispose(): Promise<void> {
    await this.ctx.dispose();
  }
}
