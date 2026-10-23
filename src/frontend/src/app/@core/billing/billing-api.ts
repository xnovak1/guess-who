import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { Donation, DonationOptions, StartedDonation } from './billing.models';

@Injectable({ providedIn: 'root' })
export class BillingApi {
  private readonly http = inject(HttpClient);

  getOptions(): Observable<DonationOptions> {
    return this.http.get<DonationOptions>('/api/billing/options');
  }

  /**
   * Starts a donation. Repeating the call with the same `idempotencyKey` (a double click, a retry) returns
   * the same donation and checkout instead of starting a second one.
   */
  donate(amountMinor: number, idempotencyKey: string): Observable<StartedDonation> {
    return this.http.post<StartedDonation>(
      '/api/billing/donations',
      { amountMinor },
      { headers: new HttpHeaders({ 'Idempotency-Key': idempotencyKey }) },
    );
  }

  getDonation(id: string): Observable<Donation> {
    return this.http.get<Donation>(`/api/billing/donations/${encodeURIComponent(id)}`);
  }
}
