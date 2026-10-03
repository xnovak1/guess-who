import { computed, inject } from '@angular/core';
import {
  patchState,
  signalStore,
  withComputed,
  withMethods,
  withProps,
  withState,
} from '@ngrx/signals';
import { Observable, Subject, firstValueFrom } from 'rxjs';
import { toApiError } from '@core/http/api-error';
import { AuthApi } from './auth-api';
import { Credentials, Session, User } from './auth.models';

export type AuthDialog = 'signup' | 'login';

export const ADMIN_ROLE = 'Admin';

interface AuthState {
  readonly user: User | null;
  /** Whether the session has been loaded at least once. */
  readonly ready: boolean;
  readonly dialog: AuthDialog | null;
  readonly pending: boolean;
  readonly error: string | null;
}

const initialState: AuthState = {
  user: null,
  ready: false,
  dialog: null,
  pending: false,
  error: null,
};

/** Who is signed in, and the sign-up / log-in dialog. */
export const AuthStore = signalStore(
  { providedIn: 'root' },
  withState(initialState),
  withProps(() => {
    const sessionChanged = new Subject<void>();
    return {
      _sessionChanged: sessionChanged,
      /** Emits after signing up, logging in or logging out, when per-player data must be reloaded. */
      sessionChanged$: sessionChanged.asObservable() as Observable<void>,
    };
  }),
  withComputed(({ user }) => ({
    signedIn: computed(() => user() !== null),
    isAdmin: computed(() => user()?.roles.includes(ADMIN_ROLE) ?? false),
  })),
  withMethods((store, api = inject(AuthApi)) => {
    async function submit(request: Observable<Session>): Promise<boolean> {
      patchState(store, { pending: true, error: null });
      try {
        const session = await firstValueFrom(request);
        patchState(store, { user: session.user, pending: false, dialog: null });
        store._sessionChanged.next();
        return true;
      } catch (error) {
        patchState(store, { pending: false, error: toApiError(error).message });
        return false;
      }
    }

    return {
      /** Loads the session; never fails, so it can gate app start-up. */
      async loadSession(): Promise<void> {
        try {
          const session = await firstValueFrom(api.getSession());
          patchState(store, { user: session.user, ready: true });
        } catch {
          patchState(store, { ready: true });
        }
      },
      openDialog(dialog: AuthDialog): void {
        patchState(store, { dialog, error: null });
      },
      closeDialog(): void {
        if (!store.pending()) {
          patchState(store, { dialog: null, error: null });
        }
      },
      register(credentials: Credentials): Promise<boolean> {
        return submit(api.register(credentials));
      },
      login(credentials: Credentials): Promise<boolean> {
        return submit(api.login(credentials));
      },
      async logout(): Promise<void> {
        try {
          await firstValueFrom(api.logout());
        } catch {
          // Whether or not the server still had a session, forget the user here.
        }
        patchState(store, { user: null });
        store._sessionChanged.next();
      },
    };
  }),
);

export type AuthStore = InstanceType<typeof AuthStore>;
