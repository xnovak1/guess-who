import { computed, inject } from '@angular/core';
import { patchState, signalStore, withComputed, withMethods, withState } from '@ngrx/signals';
import { firstValueFrom } from 'rxjs';
import { BillingApi } from './billing-api';
import { DonationOptions } from './billing.models';

interface BillingState {
  /** `null` until loaded (or when loading failed). */
  readonly options: DonationOptions | null;
}

/** What the donate page offers; loaded once and shared by the pages that link to it. */
export const BillingStore = signalStore(
  { providedIn: 'root' },
  withState<BillingState>({ options: null }),
  withComputed(({ options }) => ({
    enabled: computed(() => options()?.enabled ?? false),
  })),
  withMethods((store, api = inject(BillingApi)) => {
    let loading: Promise<void> | null = null;
    return {
      /** Loads the options unless already loaded; never fails (donations then stay hidden). */
      loadOptions(): Promise<void> {
        if (store.options()) {
          return Promise.resolve();
        }
        loading ??= firstValueFrom(api.getOptions())
          .then((options) => patchState(store, { options }))
          .catch(() => undefined)
          .finally(() => (loading = null));
        return loading;
      },
    };
  }),
);

export type BillingStore = InstanceType<typeof BillingStore>;
