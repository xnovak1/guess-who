import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PasswordPage } from './password-page';

describe('PasswordPage', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render() {
    const fixture = TestBed.createComponent(PasswordPage);
    await fixture.whenStable();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  function fill(element: HTMLElement, values: Record<string, string>) {
    for (const [name, value] of Object.entries(values)) {
      const input = element.querySelector<HTMLInputElement>(`input[name="${name}"]`)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    }
  }

  function submit(element: HTMLElement) {
    element.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
  }

  it('checks the new password before sending', async () => {
    const { fixture, element } = await render();

    fill(element, { current: 'old password', next: 'brand new pass', repeat: 'something else' });
    submit(element);
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain("don't match");
    http.expectNone('/api/auth/change-password');
  });

  it('changes the password', async () => {
    const { fixture, element } = await render();

    fill(element, { current: 'old password', next: 'brand new pass', repeat: 'brand new pass' });
    await fixture.whenStable();
    submit(element);
    const request = http.expectOne('/api/auth/change-password');
    expect(request.request.body).toEqual({
      currentPassword: 'old password',
      newPassword: 'brand new pass',
    });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(element.querySelector('[role="status"]')?.textContent?.trim()).toBe('Password changed.');
    expect(element.querySelector<HTMLInputElement>('input[name="current"]')!.value).toBe('');
  });

  it('shows why the server refused', async () => {
    const { fixture, element } = await render();

    fill(element, { current: 'wrong', next: 'brand new pass', repeat: 'brand new pass' });
    submit(element);
    http
      .expectOne('/api/auth/change-password')
      .flush(
        { detail: 'The current password is wrong.', code: 'identity.current_password_wrong' },
        { status: 400, statusText: 'Bad Request' },
      );
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent?.trim()).toBe(
      'The current password is wrong.',
    );
  });
});
