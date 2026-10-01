import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AuthStore } from '../auth.store';
import { AuthDialog } from './auth-dialog';

describe('AuthDialog', () => {
  let http: HttpTestingController;
  let auth: AuthStore;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthStore);
  });

  afterEach(() => http.verify());

  async function render(mode: 'signup' | 'login') {
    auth.openDialog(mode);
    const fixture = TestBed.createComponent(AuthDialog);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, element, dialog: element.querySelector('dialog')! };
  }

  function fill(element: HTMLElement, name: string, value: string) {
    const input = element.querySelector<HTMLInputElement>(`input[name="${name}"]`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  function submit(element: HTMLElement) {
    element.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
  }

  it('shows the sign-up form with three fields', async () => {
    const { element, dialog } = await render('signup');

    expect(dialog.open).toBe(true);
    expect(element.querySelector('#auth-title')?.textContent?.trim()).toBe('Create account');
    expect(element.querySelectorAll('input')).toHaveLength(3);
    expect(element.querySelector('input[name="password"]')?.getAttribute('autocomplete')).toBe(
      'new-password',
    );
  });

  it('checks the fields before sending anything', async () => {
    const { fixture, element } = await render('signup');

    fill(element, 'username', 'a b');
    fill(element, 'password', 'short');
    fill(element, 'repeat', 'different');
    submit(element);
    await fixture.whenStable();

    expect(element.querySelector('#username-error')?.textContent).toContain('letters, digits');
    expect(element.querySelector('#password-error')?.textContent).toContain('at least 8');
    expect(element.querySelector('#repeat-error')?.textContent).toContain("don't match");
    http.expectNone('/api/auth/register');
  });

  it('signs up and closes', async () => {
    const { fixture, element, dialog } = await render('signup');

    fill(element, 'username', '  jane_doe ');
    fill(element, 'password', 'long enough');
    fill(element, 'repeat', 'long enough');
    submit(element);

    const request = http.expectOne('/api/auth/register');
    expect(request.request.body).toEqual({ username: 'jane_doe', password: 'long enough' });
    request.flush({ user: { id: '1', username: 'jane_doe', roles: ['User'] } });
    await fixture.whenStable();

    expect(auth.user()?.username).toBe('jane_doe');
    expect(dialog.open).toBe(false);
  });

  it('shows why the server refused', async () => {
    const { fixture, element } = await render('signup');

    fill(element, 'username', 'jane_doe');
    fill(element, 'password', 'long enough');
    fill(element, 'repeat', 'long enough');
    submit(element);
    http
      .expectOne('/api/auth/register')
      .flush(
        { detail: 'That username is already taken.', code: 'identity.username_taken' },
        { status: 409, statusText: 'Conflict' },
      );
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent?.trim()).toBe(
      'That username is already taken.',
    );
  });

  it('switches to logging in, which needs no repeated password', async () => {
    const { fixture, element } = await render('signup');

    element.querySelector<HTMLButtonElement>('.switch .link')!.click();
    await fixture.whenStable();

    expect(element.querySelector('#auth-title')?.textContent?.trim()).toBe('Log in');
    expect(element.querySelectorAll('input')).toHaveLength(2);

    fill(element, 'username', 'jane_doe');
    fill(element, 'password', 'whatever');
    submit(element);
    http
      .expectOne('/api/auth/login')
      .flush({ user: { id: '1', username: 'jane_doe', roles: ['User'] } });
  });

  it('closes on the close button', async () => {
    const { fixture, element, dialog } = await render('login');

    element.querySelector<HTMLButtonElement>('.close')!.click();
    await fixture.whenStable();

    expect(auth.dialog()).toBeNull();
    expect(dialog.open).toBe(false);
  });
});
