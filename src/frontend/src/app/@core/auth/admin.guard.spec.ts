import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, UrlTree, provideRouter } from '@angular/router';
import { adminGuard } from './admin.guard';
import { AuthStore } from './auth.store';

describe('adminGuard', () => {
  let http: HttpTestingController;
  let auth: AuthStore;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthStore);
  });

  async function signIn(user: { id: string; username: string; roles: string[] } | null) {
    const loading = auth.loadSession();
    http.expectOne('/api/auth/me').flush({ user });
    await loading;
  }

  const run = () =>
    TestBed.runInInjectionContext(() => adminGuard({} as never, [] as never, {} as never));
  const url = (result: unknown) => TestBed.inject(Router).serializeUrl(result as UrlTree);

  it('lets admins in', async () => {
    await signIn({ id: '1', username: 'boss', roles: ['Admin', 'User'] });

    expect(auth.isAdmin()).toBe(true);
    expect(run()).toBe(true);
  });

  it('sends other players to the game', async () => {
    await signIn({ id: '2', username: 'jane_doe', roles: ['User'] });

    const result = run();

    expect(auth.isAdmin()).toBe(false);
    expect(result).toBeInstanceOf(UrlTree);
    expect(url(result)).toBe('/');
    expect(auth.dialog()).toBeNull();
  });

  it('asks anonymous visitors to log in', async () => {
    await signIn(null);

    const result = run();

    expect(url(result)).toBe('/');
    expect(auth.dialog()).toBe('login');
  });
});
