/** Mirrors the backend `/api/billing` contract. Amounts are in minor units (euro cents). */

export interface DonationOptions {
  readonly enabled: boolean;
  /** Payment provider name, e.g. `stripe` or `fake`. */
  readonly provider: string;
  /** ISO 4217 code, lower case. */
  readonly currency: string;
  readonly presetsMinor: readonly number[];
  readonly minMinor: number;
  readonly maxMinor: number;
}

export type DonationStatus = 'Pending' | 'Paid' | 'Failed' | 'Expired';

export interface Donation {
  readonly id: string;
  readonly amountMinor: number;
  readonly currency: string;
  readonly status: DonationStatus;
  /** Made while signed in, so it counts towards the supporter badge. */
  readonly earnsBadge: boolean;
  readonly createdAt: string;
  readonly paidAt: string | null;
}

export interface StartedDonation {
  readonly donation: Donation;
  /** The payment page; `null` when the donation is already paid. */
  readonly checkoutUrl: string | null;
}

/** "€3" for whole amounts, "€2.50" otherwise. */
export function formatAmount(minor: number, currency = 'eur'): string {
  return new Intl.NumberFormat('en-IE', {
    style: 'currency',
    currency: currency.toUpperCase(),
    minimumFractionDigits: minor % 100 === 0 ? 0 : 2,
  }).format(minor / 100);
}

/**
 * A random UUID (v4) naming one donation attempt. `crypto.randomUUID` exists only on HTTPS and localhost, so
 * plain-HTTP deployments fall back to building one from `crypto.getRandomValues`.
 */
export function newIdempotencyKey(): string {
  if (typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;
  const hex = [...bytes].map((b) => b.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}
