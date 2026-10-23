import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthStore } from '@core/auth/auth.store';
import { Header } from './header';

describe('Header', () => {
  let http: HttpTestingController;
  let auth: AuthStore;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthStore);
  });

  afterEach(() => http.verify());

  async function render(
    user: { id: string; username: string; roles: string[]; isSupporter?: boolean } | null,
  ) {
    const loading = auth.loadSession();
    http.expectOne('/api/auth/me').flush({ user });
    await loading;
    const fixture = TestBed.createComponent(Header);
    await fixture.whenStable();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('offers anonymous visitors to log in', async () => {
    const { element } = await render(null);

    const button = element.querySelector<HTMLButtonElement>('.pill')!;
    expect(button.textContent?.trim()).toBe('Log in');

    button.click();
    expect(auth.dialog()).toBe('login');
  });

  it('shows the signed-in user with a log-out menu', async () => {
    const { fixture, element } = await render({ id: '1', username: 'jane_doe', roles: ['User'] });

    const button = element.querySelector<HTMLButtonElement>('.pill')!;
    expect(button.textContent?.trim()).toBe('@jane_doe');
    expect(button.querySelector('app-supporter-badge')).toBeNull();
    expect(element.querySelector('[role="menu"]')).toBeNull();

    button.click();
    await fixture.whenStable();
    expect(button.getAttribute('aria-expanded')).toBe('true');

    expect(element.querySelector('a[role="menuitem"]')?.getAttribute('href')).toBe(
      '/account/stats',
    );
    element.querySelector<HTMLButtonElement>('button[role="menuitem"]')!.click();
    http.expectOne('/api/auth/logout').flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(auth.user()).toBeNull();
    expect(element.querySelector('.pill')?.textContent?.trim()).toBe('Log in');
  });

  it('links admins to the admin dashboard', async () => {
    const { fixture, element } = await render({
      id: '1',
      username: 'boss',
      roles: ['Admin', 'User'],
    });

    element.querySelector<HTMLButtonElement>('.pill')!.click();
    await fixture.whenStable();

    const links = [...element.querySelectorAll('a[role="menuitem"]')].map((a) =>
      a.getAttribute('href'),
    );
    expect(links).toEqual(['/account/stats', '/admin']);
  });

  it('shows no admin link to other players', async () => {
    const { fixture, element } = await render({ id: '1', username: 'jane_doe', roles: ['User'] });

    element.querySelector<HTMLButtonElement>('.pill')!.click();
    await fixture.whenStable();

    expect(element.querySelector('a[href="/admin"]')).toBeNull();
  });

  it('shows a supporter badge next to donors', async () => {
    const { element } = await render({
      id: '1',
      username: 'jane_doe',
      roles: ['User'],
      isSupporter: true,
    });

    const badge = element.querySelector('.pill app-supporter-badge');
    expect(badge?.getAttribute('aria-label')).toBe('Supporter');
  });
});
