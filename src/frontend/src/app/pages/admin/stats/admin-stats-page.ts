import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { toApiError } from '@core/http/api-error';
import { AdminApi } from '../data/admin-api';
import { TodayPlayerFilter, TodayPlayerRow } from '../data/admin.models';
import { pagedListStore } from '../data/paged-list.store';
import { DataTable, TableColumn } from '../ui/data-table/data-table';
import { TableCell } from '../ui/data-table/table-cell';
import { parseFlag } from '../ui/labels';

export const TodayPlayersList = pagedListStore<TodayPlayerRow, TodayPlayerFilter>({
  filter: { search: '', solved: null },
  pageSize: 10,
  load: (api, query, filter) => api.getTodayPlayers(query, filter),
});

/** Key figures: users, today's players (and which of them are registered), all time and the catalog. */
@Component({
  selector: 'app-admin-stats-page',
  imports: [DataTable, TableCell, DatePipe, DecimalPipe],
  templateUrl: './admin-stats-page.html',
  styleUrls: ['../admin-common.css', './admin-stats-page.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [TodayPlayersList],
})
export class AdminStatsPage {
  private readonly api = inject(AdminApi);
  protected readonly overview = rxResource({ stream: () => this.api.getOverview() });
  protected readonly players = inject(TodayPlayersList);

  protected readonly error = computed(() =>
    this.overview.error() ? toApiError(this.overview.error()).message : null,
  );

  /** Bars of the last days, scaled to the busiest day. */
  protected readonly chart = computed(() => {
    const days = this.overview.value()?.recentDays ?? [];
    const max = Math.max(1, ...days.map((d) => d.players));
    return {
      max,
      days: days.map((day, index) => ({
        ...day,
        height: (100 * day.players) / max,
        // Label every other day from the latest backwards, so today always has one.
        labelled: (days.length - 1 - index) % 2 === 0,
      })),
    };
  });

  protected readonly columns: readonly TableColumn[] = [
    { key: 'username', label: 'Player', sortKey: 'username' },
    { key: 'solved', label: 'Result', sortKey: 'solved' },
    { key: 'questions', label: 'Questions', sortKey: 'questions', align: 'end' },
  ];

  protected onSearch(event: Event): void {
    this.players.setFilter({ search: (event.target as HTMLInputElement).value }, true);
  }

  protected onSolved(event: Event): void {
    this.players.setFilter({ solved: parseFlag((event.target as HTMLSelectElement).value) });
  }

  protected reload(): void {
    this.overview.reload();
    this.players.reload();
  }
}
