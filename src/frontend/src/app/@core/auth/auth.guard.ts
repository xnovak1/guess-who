import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthStore } from './auth.store';

/** Pages for signed-in players: anyone else is sent to the game with the log-in dialog open. */
export const authGuard: CanActivateFn = () => {
  const auth = inject(AuthStore);
  if (auth.signedIn()) {
    return true;
  }

  auth.openDialog('login');
  return inject(Router).createUrlTree(['/']);
};
