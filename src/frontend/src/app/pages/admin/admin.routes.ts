import { Routes } from '@angular/router';

/** Loaded only for admins (see `adminGuard`); every tab is its own lazy chunk. */
export const adminRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./admin-shell/admin-shell').then((m) => m.AdminShell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'today' },
      {
        path: 'today',
        title: 'Today · Admin · Guess Who',
        loadComponent: () => import('./today/today-page').then((m) => m.TodayPage),
      },
      {
        path: 'people',
        title: 'People · Admin · Guess Who',
        loadComponent: () => import('./people/people-page').then((m) => m.PeoplePage),
      },
      {
        path: 'games',
        title: 'Games · Admin · Guess Who',
        loadComponent: () => import('./games/games-page').then((m) => m.GamesPage),
      },
      {
        path: 'stats',
        title: 'Statistics · Admin · Guess Who',
        loadComponent: () => import('./stats/admin-stats-page').then((m) => m.AdminStatsPage),
      },
    ],
  },
];
