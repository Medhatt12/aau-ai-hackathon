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
        title: 'Rooms — SpacePulse',
        loadComponent: () => import('./features/rooms/rooms-page').then((m) => m.RoomsPage),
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
        path: '**',
        title: 'Page not found — SpacePulse',
        loadComponent: () => import('./features/errors/error-pages').then((m) => m.NotFound),
      },
    ],
  },
];
