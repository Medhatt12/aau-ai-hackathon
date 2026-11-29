import { Routes } from '@angular/router';
import { authGuard, roleMatch, signedOutGuard } from './core/auth/auth.guards';
import { AppShell } from './layout/app-shell';

export const routes: Routes = [
  {
    path: 'sign-in',
    title: 'Sign in — SpacePulse',
    canActivate: [signedOutGuard],
    loadComponent: () => import('./features/sign-in/sign-in-page').then((m) => m.SignInPage),
  },
  {
    path: '',
    component: AppShell,
    canMatch: [authGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'rooms' },
      {
        path: 'rooms',
        title: 'Find a room — SpacePulse',
        loadComponent: () => import('./features/rooms/rooms-page').then((m) => m.RoomsPage),
      },
      {
        // Title is replaced with "<Room name> schedule — SpacePulse" once the room is known.
        path: 'rooms/:roomId',
        title: 'Room schedule — SpacePulse',
        loadComponent: () => import('./features/rooms/room-schedule-page').then((m) => m.RoomSchedulePage),
      },
      {
        path: 'bookings',
        title: 'My bookings — SpacePulse',
        loadComponent: () => import('./features/bookings/my-bookings-page').then((m) => m.MyBookingsPage),
      },
      {
        path: 'live',
        title: 'Live status — SpacePulse',
        loadComponent: () => import('./features/live/live-status-page').then((m) => m.LiveStatusPage),
      },
      {
        // FacilityManager variant
        path: 'admin/devices',
        title: 'Devices — SpacePulse',
        canMatch: [roleMatch('FacilityManager')],
        loadComponent: () => import('./features/devices/devices-page').then((m) => m.DevicesPage),
      },
      {
        // Everyone else: Not permitted, rendered in place (same URL, no redirect)
        path: 'admin/devices',
        title: 'Devices — SpacePulse',
        loadComponent: () => import('./features/errors/error-pages').then((m) => m.NotPermitted),
      },
      {
        // US-023 Sustainability dashboard — FacilityManager variant (eco-mode spec §7)
        path: 'sustainability',
        title: 'Sustainability — SpacePulse',
        canMatch: [roleMatch('FacilityManager')],
        loadComponent: () =>
          import('./features/sustainability/sustainability-page').then((m) => m.SustainabilityPage),
      },
      {
        // Everyone else: Not permitted, rendered in place (same URL, no redirect — Devices pattern)
        path: 'sustainability',
        title: 'Sustainability — SpacePulse',
        loadComponent: () => import('./features/errors/error-pages').then((m) => m.NotPermitted),
      },
      {
        path: '**',
        title: 'Page not found — SpacePulse',
        loadComponent: () => import('./features/errors/error-pages').then((m) => m.NotFound),
      },
    ],
  },
];
