import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, debounceTime, firstValueFrom } from 'rxjs';
import { toApiError } from '@core/http/api-error';
import { AdminApi } from '../data/admin-api';
import { ImportJob, PersonFilter, PersonRow, ScheduleStatus } from '../data/admin.models';
import { ImportEvent, ImportEvents, isUnfinished } from '../data/import-events';
import { pagedListStore } from '../data/paged-list.store';
import { DataTable, TableColumn } from '../ui/data-table/data-table';
import { TableCell } from '../ui/data-table/table-cell';
import { STATUS_LABELS, importBadge, importLabel, parseFlag } from '../ui/labels';
import { PersonDialog } from './person-dialog/person-dialog';
import { RecommendDialog } from './recommend-dialog/recommend-dialog';

/** Wait after a finished job before reloading the page, so a burst of finished jobs reloads once. */
export const RELOAD_AFTER_IMPORT_MS = 500;

export const PeopleList = pagedListStore<PersonRow, PersonFilter>({
  filter: { search: '', status: null, active: null, playable: null },
  sort: 'name',
  load: (api, query, filter) => api.getPersons(query, filter),
});

/**
 * Every person in the catalog, where they stand in the puzzle schedule and how their background import is going.
 * The import column follows the backend's server-sent events live; when a job finishes, the page reloads so the
 * playable, photo and knowledge columns catch up.
 */
@Component({
  selector: 'app-people-page',
  imports: [DataTable, TableCell, DatePipe, PersonDialog, RecommendDialog],
  templateUrl: './people-page.html',
  styleUrls: ['../admin-common.css', './people-page.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [PeopleList],
})
export class PeoplePage {
  protected readonly list = inject(PeopleList);
  protected readonly statusLabels = STATUS_LABELS;
  protected readonly importLabel = importLabel;
  protected readonly importBadge = importBadge;
  protected readonly isUnfinished = isUnfinished;
  /** People whose import is being queued again right now. */
  protected readonly retrying = signal<ReadonlySet<string>>(new Set());
  /** Why queueing an import again failed. */
  protected readonly actionError = signal<string | null>(null);
  protected readonly statuses = Object.keys(STATUS_LABELS) as ScheduleStatus[];
  /** The open dialog: `'new'` adds a person, a row edits or deletes that person. */
  protected readonly editing = signal<'new' | PersonRow | null>(null);
  /** The dialog that recommends famous people to add in one go is open. */
  protected readonly recommending = signal(false);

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
    { key: 'import', label: 'Import' },
    { key: 'folder', label: 'Person ID' },
  ];

  private readonly api = inject(AdminApi);
  private readonly reloadSoon = new Subject<void>();
  private connectedBefore = false;

  constructor() {
    inject(ImportEvents)
      .events$.pipe(takeUntilDestroyed())
      .subscribe((event) => this.onImportEvent(event));
    this.reloadSoon
      .pipe(debounceTime(RELOAD_AFTER_IMPORT_MS), takeUntilDestroyed())
      .subscribe(() => this.list.reload());
  }

  /** Downloads and summarizes the article again, or only summarizes it when the article is stored. */
  protected async retry(person: PersonRow): Promise<void> {
    if (this.retrying().has(person.id)) {
      return;
    }

    this.setRetrying(person.id, true);
    this.actionError.set(null);
    try {
      const onlySummary = !!person.knowledgeFetchedAt && !person.hasSummary;
      const job = await firstValueFrom(
        onlySummary ? this.api.summarize(person.id) : this.api.refresh(person.id),
      );
      this.showJob(job);
    } catch (error) {
      this.actionError.set(`${person.displayName}: ${toApiError(error).message}`);
    } finally {
      this.setRetrying(person.id, false);
    }
  }

  private onImportEvent(event: ImportEvent): void {
    if (event.type === 'connected') {
      // The first connection comes with the first load; after a reconnection, catch up on what was missed.
      if (this.connectedBefore) {
        this.list.reload();
      }
      this.connectedBefore = true;
      return;
    }

    const shown = this.list.items().some((person) => person.id === event.job.personId);
    this.showJob(event.job);
    if (shown && !isUnfinished(event.job.status)) {
      this.reloadSoon.next();
    }
  }

  /** Shows the job on its person's row, unless the row already shows a newer job. */
  private showJob(job: ImportJob): void {
    this.list.updateItems((person) =>
      person.id === job.personId && (!person.import || person.import.createdAt <= job.createdAt)
        ? { ...person, import: job }
        : person,
    );
  }

  private setRetrying(personId: string, retrying: boolean): void {
    this.retrying.update((ids) => {
      const next = new Set(ids);
      if (retrying) {
        next.add(personId);
      } else {
        next.delete(personId);
      }
      return next;
    });
  }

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
