import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiPaths, Device, Room } from '../contracts/rest-spacepulse-api-v1';

/** Typed client for `rest:spacepulse-api@v1` resources used in ITER-00 (R1, D1). */
@Injectable({ providedIn: 'root' })
export class SpacePulseApi {
  private readonly http = inject(HttpClient);

  /** R1 `GET /rooms` */
  getRooms(): Observable<Room[]> {
    return this.http.get<Room[]>(ApiPaths.rooms);
  }

  /** D1 `GET /devices` (FacilityManager) */
  getDevices(): Observable<Device[]> {
    return this.http.get<Device[]>(ApiPaths.devices);
  }
}
