import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthStore } from '@core/auth/auth.store';
import { BillingApi } from '@core/billing/billing-api';
import { Donation, formatAmount } from '@core/billing/billing.models';
import { SupporterBadge } from '@shared/ui/supporter-badge/supporter-badge';

/** How often, and how many times, to ask whether a pending payment has been confirmed. */
export const POLL_INTERVAL_MS = 2000;
export const MAX_POLLS = 30;

type View = 'loading' | 'pending' | 'slow' | 'paid' | 'failed' | 'missing';

/**
 * Where the payment provider sends the donor back. The return itself proves nothing, so the page asks the
 * backend until the provider has confirmed the payment.
 */
@Component({
  selector: 'app-thanks-page',
  imports: [RouterLink, SupporterBadge],
  templateUrl: './thanks-page.html',
  styleUrl: './thanks-page.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ThanksPage {
  private readonly api = inject(BillingApi);
  protected readonly auth = inject(AuthStore);

  /** The donation id, from the query string. */
  readonly donation = input<string>();

  protected readonly current = signal<Donation | null>(null);
  protected readonly view = signal<View>('loading');
  protected readonly amount = computed(() => {
    const donation = this.current();
    return donation ? formatAmount(donation.amountMinor, donation.currency) : '';
  });

  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
    effect(() => {
      const id = this.donation();
      untracked(() => {
        clearTimeout(this.timer);
        this.current.set(null);
        this.view.set('loading');
        if (id) {
          void this.check(id, 1);
        } else {
          this.view.set('missing');
        }
      });
    });
  }

  private async check(id: string, attempt: number): Promise<void> {
    let donation: Donation;
    try {
      donation = await firstValueFrom(this.api.getDonation(id));
    } catch {
      this.view.set('missing');
      return;
    }

    this.current.set(donation);
    switch (donation.status) {
      case 'Paid':
        this.view.set('paid');
        if (donation.earnsBadge) {
          // The header shows the new badge once the session is reloaded.
          await this.auth.loadSession();
        }
        return;
      case 'Failed':
      case 'Expired':
        this.view.set('failed');
        return;
      default:
        if (attempt >= MAX_POLLS) {
          this.view.set('slow');
          return;
        }
        this.view.set('pending');
        this.timer = setTimeout(() => void this.check(id, attempt + 1), POLL_INTERVAL_MS);
    }
  }
}
