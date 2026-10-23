import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthStore } from '@core/auth/auth.store';
import { BillingApi } from '@core/billing/billing-api';
import { formatAmount, newIdempotencyKey } from '@core/billing/billing.models';
import { BillingStore } from '@core/billing/billing.store';
import { ExternalNavigation } from '@core/billing/external-navigation';
import { toApiError } from '@core/http/api-error';
import { SupporterBadge } from '@shared/ui/supporter-badge/supporter-badge';

const CLOSED_ATTEMPT = 'billing.donation_closed';

/** Pick an amount (a preset or your own) and go to the payment provider's checkout. */
@Component({
  selector: 'app-donate-page',
  imports: [RouterLink, SupporterBadge],
  templateUrl: './donate-page.html',
  styleUrl: './donate-page.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(window:pageshow)': 'onPageShow($event)',
  },
})
export class DonatePage {
  private readonly api = inject(BillingApi);
  private readonly router = inject(Router);
  private readonly navigation = inject(ExternalNavigation);
  protected readonly auth = inject(AuthStore);
  protected readonly billing = inject(BillingStore);

  /** Set (from the query string) when the donor came back from the checkout without paying. */
  readonly cancelled = input(false, {
    transform: (value: string | boolean | undefined) => value === true || value === 'true',
  });

  protected readonly formatAmount = formatAmount;
  /** A preset amount in cents, or `'custom'`. */
  protected readonly choice = signal<number | 'custom'>(300);
  /** The custom amount as typed, in euros. */
  protected readonly customEuros = signal('');
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  /**
   * Names the current donation attempt. It is created on the first click and kept for retries, so a double
   * click or a retried request never starts a second payment; choosing another amount starts a new attempt.
   */
  private attemptKey: string | null = null;

  protected readonly amountMinor = computed<number | null>(() => {
    const choice = this.choice();
    if (choice !== 'custom') {
      return choice;
    }
    const euros = Number(this.customEuros().replace(',', '.'));
    return this.customEuros().trim() && Number.isFinite(euros) ? Math.round(euros * 100) : null;
  });

  protected readonly amountProblem = computed(() => {
    const options = this.billing.options();
    const amount = this.amountMinor();
    if (!options || this.choice() !== 'custom' || !this.customEuros().trim()) {
      return null;
    }
    return amount === null || amount < options.minMinor || amount > options.maxMinor
      ? `Enter an amount from ${formatAmount(options.minMinor)} to ${formatAmount(options.maxMinor)}.`
      : null;
  });

  protected readonly canDonate = computed(
    () => this.amountMinor() !== null && !this.amountProblem() && !this.pending(),
  );

  constructor() {
    void this.billing.loadOptions();
  }

  protected choose(choice: number | 'custom'): void {
    this.choice.set(choice);
    this.newAttempt();
  }

  protected typeCustom(event: Event): void {
    this.customEuros.set((event.target as HTMLInputElement).value);
    this.newAttempt();
  }

  protected async donate(event: Event): Promise<void> {
    event.preventDefault();
    const amount = this.amountMinor();
    if (amount === null || this.amountProblem() || this.pending()) {
      return;
    }

    this.pending.set(true);
    this.attemptKey ??= newIdempotencyKey();
    try {
      const started = await firstValueFrom(this.api.donate(amount, this.attemptKey));
      if (started.checkoutUrl) {
        // Stay "pending" while the browser leaves for the payment page.
        this.navigation.go(started.checkoutUrl);
        return;
      }
      await this.router.navigate(['/support/thanks'], {
        queryParams: { donation: started.donation.id },
      });
    } catch (error) {
      const problem = toApiError(error);
      if (problem.code === CLOSED_ATTEMPT) {
        this.newAttempt();
      }
      this.error.set(problem.message);
    }
    this.pending.set(false);
  }

  /**
   * Coming back from the payment page with the back button can restore this page as it was left: still
   * "pending". Let the donor try again; the kept key resumes the same checkout.
   */
  protected onPageShow(event: PageTransitionEvent): void {
    if (event.persisted) {
      this.pending.set(false);
    }
  }

  private newAttempt(): void {
    this.attemptKey = null;
    this.error.set(null);
  }
}
