import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AuthStore } from './auth.store';

describe('AuthStore', () => {
  const jane = { id: '7', username: 'jane_doe', roles: ['User'] };
  let http: HttpTestingController;
  let store: AuthStore;
  let changes: number;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    store = TestBed.inject(AuthStore);
    changes = 0;
    store.sessionChanged$.subscribe(() => changes++);
  });

  afterEach(() => http.verify());

  it('loads the signed-in user', async () => {
    const loading = store.loadSession();
    http.expectOne('/api/auth/me').flush({ user: jane });
    await loading;

    expect(store.ready()).toBe(true);
    expect(store.user()).toEqual(jane);
    expect(store.signedIn()).toBe(true);
    expect(changes).toBe(0);
  });

  it('is ready even when the session cannot be loaded', async () => {
    const loading = store.loadSession();
    http.expectOne('/api/auth/me').error(new ProgressEvent('error'));
    await loading;

    expect(store.ready()).toBe(true);
    expect(store.user()).toBeNull();
  });

  it('registers, closes the dialog and announces the new session', async () => {
    store.openDialog('signup');

    const registering = store.register({ username: 'jane_doe', password: 'long enough' });
    expect(store.pending()).toBe(true);
    const request = http.expectOne('/api/auth/register');
    expect(request.request.body).toEqual({ username: 'jane_doe', password: 'long enough' });
    request.flush({ user: jane });

    expect(await registering).toBe(true);
    expect(store.user()).toEqual(jane);
    expect(store.dialog()).toBeNull();
    expect(store.pending()).toBe(false);
    expect(changes).toBe(1);
  });

  it('keeps the dialog open with the reason when logging in fails', async () => {
    store.openDialog('login');

    const loggingIn = store.login({ username: 'jane_doe', password: 'wrong one' });
    http
      .expectOne('/api/auth/login')
      .flush(
        { detail: 'Wrong username or password.', code: 'identity.invalid_credentials' },
        { status: 401, statusText: 'Unauthorized' },
      );

    expect(await loggingIn).toBe(false);
    expect(store.dialog()).toBe('login');
    expect(store.error()).toBe('Wrong username or password.');
    expect(changes).toBe(0);

    store.openDialog('signup');
    expect(store.error()).toBeNull();
  });

  it('logs out', async () => {
    const loading = store.loadSession();
    http.expectOne('/api/auth/me').flush({ user: jane });
    await loading;

    const loggingOut = store.logout();
    http.expectOne('/api/auth/logout').flush(null, { status: 204, statusText: 'No Content' });
    await loggingOut;

    expect(store.user()).toBeNull();
    expect(changes).toBe(1);
  });
});
