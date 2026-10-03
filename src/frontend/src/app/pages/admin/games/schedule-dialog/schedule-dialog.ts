import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toApiError } from '@core/http/api-error';
import { Modal } from '@shared/ui/modal/modal';
import { AdminApi } from '../../data/admin-api';
import { PersonFilter, PersonRow } from '../../data/admin.models';
import { pagedListStore } from '../../data/paged-list.store';
import { STATUS_LABELS } from '../../ui/labels';

/** Playable people, those never assigned first. */
export const CandidateList = pagedListStore<PersonRow, PersonFilter>({
  filter: { search: '', status: null, active: null, playable: true },
  pageSize: 8,
  sort: 'status',
  load: (api, query, filter) => api.getPersons(query, filter),
});

/** Picks the person of a game day. */
@Component({
  selector: 'app-schedule-dialog',
  imports: [Modal, DatePipe],
  templateUrl: './schedule-dialog.html',
  styleUrls: ['../../admin-common.css', './schedule-dialog.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [CandidateList],
})
export class ScheduleDialog {
  /** ISO date of the day to schedule. */
  readonly date = input.required<string>();
  readonly currentPersonId = input<string | null>(null);
  readonly closed = output<void>();
  readonly scheduled = output<void>();

  protected readonly candidates = inject(CandidateList);
  protected readonly statusLabels = STATUS_LABELS;
  protected readonly selected = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  private readonly api = inject(AdminApi);

  protected onSearch(event: Event): void {
    this.candidates.setFilter({ search: (event.target as HTMLInputElement).value }, true);
  }

  protected close(): void {
    if (!this.saving()) {
      this.closed.emit();
    }
  }

  protected async save(): Promise<void> {
    const personId = this.selected();
    if (!personId || this.saving()) {
      return;
    }

    this.saving.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.schedule(this.date(), personId));
      this.scheduled.emit();
    } catch (error) {
      this.error.set(toApiError(error).message);
    } finally {
      this.saving.set(false);
    }
  }
}
