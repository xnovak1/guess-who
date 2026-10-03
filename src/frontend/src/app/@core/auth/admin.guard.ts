import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { AuthStore } from './auth.store';

/**
 * Admin pages. Used as `canMatch`, so the lazily loaded admin code is never even downloaded for anyone else:
 * anonymous visitors are sent to the game with the log-in dialog open, other players just to the game.
 */
export const adminGuard: CanMatchFn = () => {
  const auth = inject(AuthStore);
  if (auth.isAdmin()) {
    return true;
  }

  if (!auth.signedIn()) {
    auth.openDialog('login');
  }
  return inject(Router).createUrlTree(['/']);
};
