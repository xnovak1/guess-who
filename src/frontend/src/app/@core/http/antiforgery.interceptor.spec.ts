import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { antiforgeryRetryInterceptor } from './antiforgery.interceptor';

describe('antiforgeryRetryInterceptor', () => {
  const rejection = { detail: 'Reload', code: 'antiforgery.invalid' };
  let http: HttpTestingController;
  let client: HttpClient;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([antiforgeryRetryInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    client = TestBed.inject(HttpClient);
  });

  afterEach(() => http.verify());

  it('refreshes the token and retries once after an antiforgery rejection', async () => {
    const result = firstValueFrom(client.post('/api/game/today/questions', { text: 'Hi?' }));

    http
      .expectOne('/api/game/today/questions')
      .flush(rejection, { status: 400, statusText: 'Bad Request' });
    http.expectOne('/api/auth/me').flush({ user: null });
    http.expectOne('/api/game/today/questions').flush({ ok: true });

    expect(await result).toEqual({ ok: true });
  });

  it('gives up after one retry', async () => {
    const result = firstValueFrom(client.post('/api/auth/logout', {}));

    http.expectOne('/api/auth/logout').flush(rejection, { status: 400, statusText: 'Bad Request' });
    http.expectOne('/api/auth/me').flush({ user: null });
    http.expectOne('/api/auth/logout').flush(rejection, { status: 400, statusText: 'Bad Request' });

    await expect(result).rejects.toMatchObject({ status: 400 });
  });

  it('leaves other errors alone', async () => {
    const result = firstValueFrom(client.post('/api/auth/login', {}));

    http
      .expectOne('/api/auth/login')
      .flush({ code: 'identity.invalid_credentials' }, { status: 401, statusText: 'Unauthorized' });

    await expect(result).rejects.toMatchObject({ status: 401 });
  });
});
