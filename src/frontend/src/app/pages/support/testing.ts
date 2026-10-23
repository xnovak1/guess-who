import { Donation, DonationOptions } from '@core/billing/billing.models';

export function donationOptions(overrides: Partial<DonationOptions> = {}): DonationOptions {
  return {
    enabled: true,
    provider: 'stripe',
    currency: 'eur',
    presetsMinor: [100, 300, 500],
    minMinor: 100,
    maxMinor: 10000,
    ...overrides,
  };
}

export function donation(overrides: Partial<Donation> = {}): Donation {
  return {
    id: 'd-1',
    amountMinor: 300,
    currency: 'eur',
    status: 'Pending',
    earnsBadge: true,
    createdAt: '2026-10-23T12:00:00Z',
    paidAt: null,
    ...overrides,
  };
}
