import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { GameDayRow, GameFilter } from '../data/admin.models';
import { pagedListStore } from '../data/paged-list.store';
import { DataTable, TableColumn } from '../ui/data-table/data-table';
import { TableCell } from '../ui/data-table/table-cell';
import { ScheduleDialog } from './schedule-dialog/schedule-dialog';

export const GamesList = pagedListStore<GameDayRow, GameFilter>({
  filter: { includePast: false, search: '', from: null, to: null },
  load: (api, query, filter) => api.getGames(query, filter),
});

/** The game days: today first, then the upcoming days, and the past on request. */
@Component({
  selector: 'app-games-page',
  imports: [DataTable, TableCell, DatePipe, ScheduleDialog],
  templateUrl: './games-page.html',
  styleUrls: ['../admin-common.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [GamesList],
})
export class GamesPage {
  protected readonly list = inject(GamesList);
  /** The day being scheduled in the dialog. */
  protected readonly scheduling = signal<GameDayRow | null>(null);

  protected readonly columns: readonly TableColumn[] = [
    { key: 'date', label: 'Date', sortKey: 'date' },
    { key: 'person', label: 'Person', sortKey: 'person' },
    { key: 'players', label: 'Players', sortKey: 'players', align: 'end' },
    { key: 'solved', label: 'Solved', sortKey: 'solved', align: 'end' },
    { key: 'solveRate', label: 'Solve rate', sortKey: 'solveRate', align: 'end' },
    { key: 'averageQuestions', label: 'Avg. questions', sortKey: 'averageQuestions', align: 'end' },
    { key: 'actions', label: 'Schedule' },
  ];

  protected readonly isToday = (row: GameDayRow) => row.state === 'Today';

  /** Future days can always be (re)assigned; today only until it has a person. */
  protected canSchedule(row: GameDayRow): boolean {
    return row.state === 'Upcoming' || (row.state === 'Today' && !row.personId);
  }

  protected onSearch(event: Event): void {
    this.list.setFilter({ search: (event.target as HTMLInputElement).value }, true);
  }

  protected onPast(event: Event): void {
    this.list.setFilter({ includePast: (event.target as HTMLInputElement).checked });
  }

  protected onDate(name: 'from' | 'to', event: Event): void {
    this.list.setFilter({ [name]: (event.target as HTMLInputElement).value || null });
  }

  protected onScheduled(): void {
    this.scheduling.set(null);
    this.list.reload();
  }
}
