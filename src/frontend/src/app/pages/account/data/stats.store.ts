import { inject } from '@angular/core';
import { patchState, signalStore, withHooks, withMethods, withState } from '@ngrx/signals';
import { rxMethod } from '@ngrx/signals/rxjs-interop';
import { EMPTY, catchError, pipe, switchMap, tap } from 'rxjs';
import { toApiError } from '@core/http/api-error';
import { StatsApi } from '@core/stats/stats-api';
import { Comparison, ComparisonPeriod, PlayerStats } from '@core/stats/stats.models';

type Status = 'loading' | 'loaded' | 'error';

interface StatsState {
  readonly mine: PlayerStats | null;
  readonly mineStatus: Status;
  readonly period: ComparisonPeriod;
  readonly comparison: Comparison | null;
  readonly comparisonStatus: Status;
  readonly error: string | null;
}

const initialState: StatsState = {
  mine: null,
  mineStatus: 'loading',
  period: 'Today',
  comparison: null,
  comparisonStatus: 'loading',
  error: null,
};

/** The signed-in player's statistics and the comparison for the selected period. */
export const StatsStore = signalStore(
  withState(initialState),
  withMethods((store, api = inject(StatsApi)) => {
    const loadMine = rxMethod<void>(
      pipe(
        tap(() => patchState(store, { mineStatus: 'loading' })),
        switchMap(() =>
          api.getMine().pipe(
            tap((mine) => patchState(store, { mine, mineStatus: 'loaded' })),
            catchError((error: unknown) => {
              patchState(store, { mineStatus: 'error', error: toApiError(error).message });
              return EMPTY;
            }),
          ),
        ),
      ),
    );

    // switchMap: when the period changes quickly, only the last selection's answer is shown.
    const loadComparison = rxMethod<ComparisonPeriod>(
      pipe(
        tap((period) => patchState(store, { period, comparisonStatus: 'loading' })),
        switchMap((period) =>
          api.compare(period).pipe(
            tap((comparison) => patchState(store, { comparison, comparisonStatus: 'loaded' })),
            catchError((error: unknown) => {
              patchState(store, { comparisonStatus: 'error', error: toApiError(error).message });
              return EMPTY;
            }),
          ),
        ),
      ),
    );

    return {
      loadMine,
      selectPeriod(period: ComparisonPeriod): void {
        loadComparison(period);
      },
      reload(): void {
        loadMine();
        loadComparison(store.period());
      },
    };
  }),
  withHooks({
    onInit(store) {
      store.reload();
    },
  }),
);

export type StatsStore = InstanceType<typeof StatsStore>;
