import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { donation } from '../testing';
import { MAX_POLLS, POLL_INTERVAL_MS, ThanksPage } from './thanks-page';

describe('ThanksPage', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    // Real timers first, so a failing verify cannot leave fake ones behind for other specs.
    vi.useRealTimers();
    http.verify();
  });

  function render(id: string | null = 'd-1') {
    const fixture = TestBed.createComponent(ThanksPage);
    fixture.componentRef.setInput('donation', id ?? undefined);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  async function answer(fixture: { whenStable(): Promise<unknown> }, body: object) {
    http.expectOne('/api/billing/donations/d-1').flush(body);
    await vi.advanceTimersByTimeAsync(0);
    await fixture.whenStable();
  }

  it('waits for the confirmation, then thanks the donor and refreshes the badge', async () => {
    const { fixture, element } = render();

    await answer(fixture, donation());
    expect(element.querySelector('h1')?.textContent).toContain('Confirming your payment');

    await vi.advanceTimersByTimeAsync(POLL_INTERVAL_MS);
    http.expectOne('/api/billing/donations/d-1').flush(donation({ status: 'Paid' }));
    await vi.advanceTimersByTimeAsync(0);
    http
      .expectOne('/api/auth/me')
      .flush({ user: { id: '1', username: 'jane_doe', roles: ['User'], isSupporter: true } });
    await vi.advanceTimersByTimeAsync(0);
    await fixture.whenStable();

    expect(element.querySelector('h1')?.textContent).toContain('Thank you!');
    expect(element.querySelector('.lead')?.textContent).toContain('€3');
    expect(element.querySelector('.note')?.textContent).toContain('next to @jane_doe');
  });

  it('tells anonymous donors there is no badge this time', async () => {
    const { fixture, element } = render();

    await answer(fixture, donation({ status: 'Paid', earnsBadge: false }));

    expect(element.querySelector('h1')?.textContent).toContain('Thank you!');
    expect(element.querySelector('.note')?.textContent).toContain("there's no supporter badge");
  });

  it('offers another try when the payment failed', async () => {
    const { fixture, element } = render();

    await answer(fixture, donation({ status: 'Expired' }));

    expect(element.querySelector('h1')?.textContent).toContain("didn't go through");
    expect(element.querySelector('a.primary')?.getAttribute('href')).toBe('/support');
  });

  it('stops asking after a while', async () => {
    const { fixture, element } = render();

    for (let attempt = 1; attempt <= MAX_POLLS; attempt++) {
      await answer(fixture, donation());
      await vi.advanceTimersByTimeAsync(POLL_INTERVAL_MS);
    }

    expect(element.querySelector('h1')?.textContent).toContain('Almost there');
  });

  it('says so when the donation cannot be found', async () => {
    const { fixture, element } = render();

    http
      .expectOne('/api/billing/donations/d-1')
      .flush({ code: 'billing.not_found' }, { status: 404, statusText: 'Not Found' });
    await vi.advanceTimersByTimeAsync(0);
    await fixture.whenStable();

    expect(element.querySelector('h1')?.textContent).toContain('Donation not found');
  });

  it('needs a donation id', async () => {
    const { fixture, element } = render(null);
    await fixture.whenStable();

    expect(element.querySelector('h1')?.textContent).toContain('Donation not found');
  });
});
