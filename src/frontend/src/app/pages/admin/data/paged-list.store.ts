import { Signal, computed, inject } from '@angular/core';
import {
  patchState,
  signalStore,
  withComputed,
  withHooks,
  withMethods,
  withState,
} from '@ngrx/signals';
import { rxMethod } from '@ngrx/signals/rxjs-interop';
import { EMPTY, Observable, catchError, pipe, switchMap, tap, timer } from 'rxjs';
import { toApiError } from '@core/http/api-error';
import { AdminApi } from './admin-api';
import { PageQuery, PagedResult } from './admin.models';

export type ListStatus = 'loading' | 'loaded' | 'error';

/** Delay before a typed filter (e.g. a search box) is sent, so each keystroke does not hit the server. */
export const TYPING_DEBOUNCE_MS = 300;

export const PAGE_SIZES = [10, 20, 50] as const;

export interface PagedListConfig<T, F> {
  readonly filter: F;
  readonly pageSize?: number;
  /** Sort column key; `null` for the server's default order. */
  readonly sort?: string | null;
  readonly desc?: boolean;
  readonly load: (api: AdminApi, query: PageQuery, filter: F) => Observable<PagedResult<T>>;
}

interface PagedListState<T, F> {
  readonly items: readonly T[];
  readonly total: number;
  readonly page: number;
  readonly pageSize: number;
  readonly sort: string | null;
  readonly desc: boolean;
  readonly filter: F;
  readonly status: ListStatus;
  readonly error: string | null;
}

/** What the data table needs from a list, independent of its row and filter types. */
export interface PagedListView {
  readonly items: Signal<readonly unknown[]>;
  readonly total: Signal<number>;
  readonly page: Signal<number>;
  readonly pageSize: Signal<number>;
  readonly pageCount: Signal<number>;
  readonly sort: Signal<string | null>;
  readonly desc: Signal<boolean>;
  readonly status: Signal<ListStatus>;
  readonly error: Signal<string | null>;
  setPage(page: number): void;
  setPageSize(pageSize: number): void;
  toggleSort(key: string): void;
  reload(): void;
}

/**
 * A server-side paged, sorted and filtered list. Every change of page, sort or filter asks the server
 * again; a newer request cancels an older one still in flight.
 */
export function pagedListStore<T, F extends object>(config: PagedListConfig<T, F>) {
  const defaultSort = config.sort ?? null;
  const defaultDesc = config.desc ?? false;

  const initialState: PagedListState<T, F> = {
    items: [],
    total: 0,
    page: 1,
    pageSize: config.pageSize ?? 20,
    sort: defaultSort,
    desc: defaultDesc,
    filter: config.filter,
    status: 'loading',
    error: null,
  };

  return signalStore(
    withState(initialState),
    withComputed(({ total, pageSize }) => ({
      pageCount: computed(() => Math.max(1, Math.ceil(total() / pageSize()))),
    })),
    withMethods((store, api = inject(AdminApi)) => {
      const query = (): PageQuery => ({
        page: store.page(),
        pageSize: store.pageSize(),
        sort: store.sort(),
        desc: store.desc(),
      });

      // The number is how long to wait before asking; switchMap drops answers to outdated requests.
      const load = rxMethod<number>(
        pipe(
          tap(() => patchState(store, { status: 'loading', error: null })),
          switchMap((delay) =>
            timer(delay).pipe(
              switchMap(() => config.load(api, query(), store.filter())),
              tap((result) =>
                patchState(store, {
                  items: result.items,
                  total: result.total,
                  status: 'loaded',
                }),
              ),
              catchError((error: unknown) => {
                patchState(store, { status: 'error', error: toApiError(error).message });
                return EMPTY;
              }),
            ),
          ),
        ),
      );

      return {
        reload(): void {
          load(0);
        },
        setPage(page: number): void {
          patchState(store, { page: Math.min(Math.max(1, page), store.pageCount()) });
          load(0);
        },
        setPageSize(pageSize: number): void {
          patchState(store, { pageSize, page: 1 });
          load(0);
        },
        /** Ascending, then descending, then back to the default order. */
        toggleSort(key: string): void {
          if (store.sort() !== key) {
            patchState(store, { sort: key, desc: false, page: 1 });
          } else if (!store.desc()) {
            patchState(store, { desc: true, page: 1 });
          } else {
            patchState(store, { sort: defaultSort, desc: defaultDesc, page: 1 });
          }
          load(0);
        },
        /** Changes rows already loaded, e.g. from a live update, without asking the server. */
        updateItems(update: (item: T) => T): void {
          patchState(store, { items: store.items().map(update) });
        },
        /** Changes filters and goes back to the first page; `typing` waits for the user to pause. */
        setFilter(patch: Partial<F>, typing = false): void {
          patchState(store, { filter: { ...store.filter(), ...patch }, page: 1 });
          load(typing ? TYPING_DEBOUNCE_MS : 0);
        },
      };
    }),
    withHooks({
      onInit(store) {
        store.reload();
      },
    }),
  );
}
