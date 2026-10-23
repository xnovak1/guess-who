import { Routes } from '@angular/router';
import { adminGuard } from '@core/auth/admin.guard';
import { authGuard } from '@core/auth/auth.guard';

export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    title: 'Guess Who',
    loadComponent: () => import('./pages/game/game-page/game-page').then((m) => m.GamePage),
  },
  {
    path: 'account',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./pages/account/account-shell/account-shell').then((m) => m.AccountShell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'stats' },
      {
        path: 'stats',
        title: 'My stats · Guess Who',
        data: { view: 'mine' },
        loadComponent: () =>
          import('./pages/account/stats-page/stats-page').then((m) => m.StatsPage),
      },
      {
        path: 'stats/compare',
        title: 'Compare · Guess Who',
        data: { view: 'compare' },
        loadComponent: () =>
          import('./pages/account/stats-page/stats-page').then((m) => m.StatsPage),
      },
      {
        path: 'profile',
        title: 'Profile · Guess Who',
        loadComponent: () =>
          import('./pages/account/profile-page/profile-page').then((m) => m.ProfilePage),
      },
      {
        path: 'password',
        title: 'Change password · Guess Who',
        loadComponent: () =>
          import('./pages/account/password-page/password-page').then((m) => m.PasswordPage),
      },
    ],
  },
  {
    path: 'support',
    title: 'Support Guess Who',
    loadComponent: () =>
      import('./pages/support/donate-page/donate-page').then((m) => m.DonatePage),
  },
  {
    path: 'support/thanks',
    title: 'Thank you · Guess Who',
    loadComponent: () =>
      import('./pages/support/thanks-page/thanks-page').then((m) => m.ThanksPage),
  },
  {
    // canMatch: the admin code is downloaded only after the guard lets an admin through.
    path: 'admin',
    canMatch: [adminGuard],
    loadChildren: () => import('./pages/admin/admin.routes').then((m) => m.adminRoutes),
  },
  { path: '**', redirectTo: '' },
];
