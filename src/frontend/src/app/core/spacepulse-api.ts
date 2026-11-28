import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import {
  ApiPaths,
  Booking,
  CancelBookingRequest,
  CreateBookingRequest,
  Device,
  Room,
  ScheduleItem,
} from '../contracts/rest-spacepulse-api-v1';

/** Typed client for `rest:spacepulse-api@v1` (R1–R3, B1, B2, B4, D1). All instants are UTC ISO strings (`…Z`). */
@Injectable({ providedIn: 'root' })
export class SpacePulseApi {
  private readonly http = inject(HttpClient);

  /** R1 `GET /rooms` */
  getRooms(): Observable<Room[]> {
    return this.http.get<Room[]>(ApiPaths.rooms);
  }

  /** R2 `GET /rooms/availability` — free rooms with `capacity ≥ attendees`, sorted by name. */
  getAvailability(startUtc: string, endUtc: string, attendees: number): Observable<Room[]> {
    return this.http.get<Room[]>(ApiPaths.availability, {
      params: { startUtc, endUtc, attendees: attendees.toString() },
    });
  }

  /** R3 `GET /rooms/{roomId}/schedule` (window ≤ 7 days), visibility-filtered by the server (BR-009). */
  getSchedule(roomId: string, fromUtc: string, toUtc: string): Observable<ScheduleItem[]> {
    return this.http.get<ScheduleItem[]>(ApiPaths.schedule(roomId), { params: { fromUtc, toUtc } });
  }

  /** B1 `POST /bookings` */
  createBooking(request: CreateBookingRequest): Observable<Booking> {
    return this.http.post<Booking>(ApiPaths.bookings, request);
  }

  /** B2 `GET /bookings/mine` — own bookings of all statuses, by start. */
  getMyBookings(fromUtc: string, toUtc: string): Observable<Booking[]> {
    return this.http.get<Booking[]>(ApiPaths.bookingsMine, { params: { fromUtc, toUtc } });
  }

  /** B4 `POST /bookings/{id}/cancel` — `{}` for own bookings, `{reason}` for FM on behalf. */
  cancelBooking(bookingId: string, request: CancelBookingRequest = {}): Observable<Booking> {
    return this.http.post<Booking>(ApiPaths.cancelBooking(bookingId), request);
  }

  /** D1 `GET /devices` (FacilityManager) */
  getDevices(): Observable<Device[]> {
    return this.http.get<Device[]>(ApiPaths.devices);
  }
}
