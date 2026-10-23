import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { BillingStore } from '@core/billing/billing.store';
import { ExternalNavigation } from '@core/billing/external-navigation';
import { donation, donationOptions } from '../testing';
import { DonatePage } from './donate-page';

describe('DonatePage', () => {
  let http: HttpTestingController;
  let go: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    go = vi.fn();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ExternalNavigation, useValue: { go } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render(options = donationOptions(), cancelled = false) {
    const fixture = TestBed.createComponent(DonatePage);
    fixture.componentRef.setInput('cancelled', cancelled ? 'true' : undefined);
    fixture.detectChanges();
    http.expectOne('/api/billing/options').flush(options);
    await TestBed.inject(BillingStore).loadOptions();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, element };
  }

  const choices = (element: HTMLElement) =>
    [...element.querySelectorAll('.choice')].map((c) => [
      c.textContent?.trim(),
      c.getAttribute('aria-checked'),
    ]);
  const submitButton = (element: HTMLElement) =>
    element.querySelector<HTMLButtonElement>('.submit')!;
  const submit = (element: HTMLElement) =>
    element.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));

  function typeAmount(element: HTMLElement, value: string) {
    const input = element.querySelector<HTMLInputElement>('input[name="amount"]')!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  it('offers the presets, with 3 € chosen', async () => {
    const { element } = await render();

    expect(choices(element)).toEqual([
      ['€1', 'false'],
      ['€3', 'true'],
      ['€5', 'false'],
      ['Other', 'false'],
    ]);
    expect(submitButton(element).textContent?.trim()).toBe('Donate €3');
    expect(element.querySelector('.fineprint')?.textContent).toContain('test mode');
  });

  it('sends the donor to the checkout, with an idempotency key', async () => {
    const { fixture, element } = await render();

    submit(element);
    const request = http.expectOne('/api/billing/donations');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ amountMinor: 300 });
    expect(request.request.headers.get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/);
    request.flush({ donation: donation(), checkoutUrl: 'https://checkout.stripe.com/c/pay/cs_1' });
    await fixture.whenStable();

    expect(go).toHaveBeenCalledWith('https://checkout.stripe.com/c/pay/cs_1');
    expect(submitButton(element).disabled).toBe(true);
  });

  it('resumes the same checkout after coming back with the back button', async () => {
    const { fixture, element } = await render();

    submit(element);
    let request = http.expectOne('/api/billing/donations');
    const key = request.request.headers.get('Idempotency-Key');
    request.flush({ donation: donation(), checkoutUrl: 'https://checkout.stripe.com/c/pay/cs_1' });
    await fixture.whenStable();

    window.dispatchEvent(new PageTransitionEvent('pageshow', { persisted: true }));
    await fixture.whenStable();
    expect(submitButton(element).disabled).toBe(false);

    submit(element);
    request = http.expectOne('/api/billing/donations');
    expect(request.request.headers.get('Idempotency-Key')).toBe(key);
  });

  it('starts only one payment when Donate is clicked twice', async () => {
    const { fixture, element } = await render();

    submit(element);
    await fixture.whenStable();
    expect(submitButton(element).disabled).toBe(true);
    submit(element);

    http.expectOne('/api/billing/donations');
  });

  it('retries with the same key, and uses a new one for another amount', async () => {
    const { fixture, element } = await render();
    const keys: (string | null)[] = [];

    submit(element);
    let request = http.expectOne('/api/billing/donations');
    keys.push(request.request.headers.get('Idempotency-Key'));
    request.flush(null, { status: 0, statusText: 'Unknown Error' });
    await fixture.whenStable();
    expect(element.querySelector('[role="alert"]')?.textContent).toContain(
      "Can't reach the server",
    );

    submit(element);
    request = http.expectOne('/api/billing/donations');
    keys.push(request.request.headers.get('Idempotency-Key'));
    request.flush(null, { status: 503, statusText: 'Service Unavailable' });
    await fixture.whenStable();

    element.querySelectorAll<HTMLButtonElement>('.choice')[2].click();
    await fixture.whenStable();
    submit(element);
    request = http.expectOne('/api/billing/donations');
    keys.push(request.request.headers.get('Idempotency-Key'));
    expect(request.request.body).toEqual({ amountMinor: 500 });

    expect(keys[1]).toBe(keys[0]);
    expect(keys[2]).not.toBe(keys[0]);
  });

  it('starts a new attempt after the previous one has ended', async () => {
    const { fixture, element } = await render();

    submit(element);
    let request = http.expectOne('/api/billing/donations');
    const first = request.request.headers.get('Idempotency-Key');
    request.flush(
      { detail: 'This payment attempt has ended.', code: 'billing.donation_closed' },
      { status: 409, statusText: 'Conflict' },
    );
    await fixture.whenStable();

    submit(element);
    request = http.expectOne('/api/billing/donations');
    expect(request.request.headers.get('Idempotency-Key')).not.toBe(first);
  });

  it('goes to the thank-you page when the donation is already paid', async () => {
    const { fixture, element } = await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    submit(element);
    http
      .expectOne('/api/billing/donations')
      .flush({ donation: donation({ status: 'Paid' }), checkoutUrl: null });
    await fixture.whenStable();

    expect(go).not.toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith(['/support/thanks'], {
      queryParams: { donation: 'd-1' },
    });
  });

  it('checks a custom amount against the limits', async () => {
    const { fixture, element } = await render();

    element.querySelectorAll<HTMLButtonElement>('.choice')[3].click();
    await fixture.whenStable();
    expect(submitButton(element).disabled).toBe(true);

    typeAmount(element, '250');
    await fixture.whenStable();
    expect(element.querySelector('[role="alert"]')?.textContent).toContain('from €1 to €100');
    expect(submitButton(element).disabled).toBe(true);

    typeAmount(element, '7,50');
    await fixture.whenStable();
    expect(element.querySelector('[role="alert"]')).toBeNull();
    expect(submitButton(element).textContent?.trim()).toBe('Donate €7.50');

    submit(element);
    expect(http.expectOne('/api/billing/donations').request.body).toEqual({ amountMinor: 750 });
  });

  it('invites anonymous donors to log in for the badge', async () => {
    const { element } = await render();

    expect(element.querySelector('.badge-note')?.textContent).toContain(
      'before donating to get a supporter badge',
    );
  });

  it('says so when the payment was cancelled', async () => {
    const { element } = await render(donationOptions(), true);

    expect(element.querySelector('.notice')?.textContent).toContain('Nothing was charged');
  });

  it('explains when donations are off', async () => {
    const { element } = await render(donationOptions({ enabled: false }));

    expect(element.querySelector('form')).toBeNull();
    expect(element.textContent).toContain("Donations aren't available right now");
  });
});
