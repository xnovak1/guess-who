import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { PersonFilter, PersonRow, ScheduleStatus } from '../data/admin.models';
import { pagedListStore } from '../data/paged-list.store';
import { DataTable, TableColumn } from '../ui/data-table/data-table';
import { TableCell } from '../ui/data-table/table-cell';
import { STATUS_LABELS, parseFlag } from '../ui/labels';
import { PersonDialog } from './person-dialog/person-dialog';

export const PeopleList = pagedListStore<PersonRow, PersonFilter>({
  filter: { search: '', status: null, active: null, playable: null },
  sort: 'name',
  load: (api, query, filter) => api.getPersons(query, filter),
});

/** Every person in the catalog and where they stand in the puzzle schedule. */
@Component({
  selector: 'app-people-page',
  imports: [DataTable, TableCell, DatePipe, PersonDialog],
  templateUrl: './people-page.html',
  styleUrls: ['../admin-common.css', './people-page.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [PeopleList],
})
export class PeoplePage {
  protected readonly list = inject(PeopleList);
  protected readonly statusLabels = STATUS_LABELS;
  protected readonly statuses = Object.keys(STATUS_LABELS) as ScheduleStatus[];
  /** The open dialog: `'new'` adds a person, an id edits that person's accepted names. */
  protected readonly editing = signal<'new' | string | null>(null);

  protected readonly columns: readonly TableColumn[] = [
    { key: 'name', label: 'Name', sortKey: 'name' },
    { key: 'status', label: 'Status', sortKey: 'status' },
    { key: 'lastPlayed', label: 'Last played', sortKey: 'lastPlayed' },
    { key: 'nextPlanned', label: 'Next planned', sortKey: 'nextPlanned' },
    { key: 'timesPlayed', label: 'Times played', sortKey: 'timesPlayed', align: 'end' },
    { key: 'playable', label: 'Playable' },
    { key: 'active', label: 'Active' },
    { key: 'photo', label: 'Photo' },
    { key: 'knowledge', label: 'Knowledge' },
    { key: 'folder', label: 'S3 folder' },
  ];

  protected onSaved(): void {
    this.editing.set(null);
    this.list.reload();
  }

  protected onSearch(event: Event): void {
    this.list.setFilter({ search: (event.target as HTMLInputElement).value }, true);
  }

  protected onStatus(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.list.setFilter({ status: value ? (value as ScheduleStatus) : null });
  }

  protected onFlag(name: 'active' | 'playable', event: Event): void {
    this.list.setFilter({ [name]: parseFlag((event.target as HTMLSelectElement).value) });
  }
}
