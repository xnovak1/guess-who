import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    title: 'Guess Who',
    loadComponent: () => import('./pages/game/game-page/game-page').then((m) => m.GamePage),
  },
  { path: '**', redirectTo: '' },
];
