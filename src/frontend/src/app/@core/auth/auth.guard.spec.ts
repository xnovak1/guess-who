import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, UrlTree, provideRouter } from '@angular/router';
import { authGuard } from './auth.guard';
import { AuthStore } from './auth.store';

describe('authGuard', () => {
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

  const run = () => TestBed.runInInjectionContext(() => authGuard({} as never, {} as never));

  it('lets signed-in players in', async () => {
    await signIn({ id: '1', username: 'jane_doe', roles: ['User'] });

    expect(run()).toBe(true);
  });

  it('sends anonymous visitors to the game with the log-in dialog open', async () => {
    await signIn(null);

    const result = run();

    expect(result).toBeInstanceOf(UrlTree);
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/');
    expect(auth.dialog()).toBe('login');
  });
});
