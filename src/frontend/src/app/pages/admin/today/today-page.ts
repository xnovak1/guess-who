import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { toApiError } from '@core/http/api-error';
import { AdminApi } from '../data/admin-api';

/** Today's famous person and how the day is going. */
@Component({
  selector: 'app-today-page',
  imports: [DatePipe, DecimalPipe, RouterLink],
  templateUrl: './today-page.html',
  styleUrls: ['../admin-common.css', './today-page.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodayPage {
  protected readonly api = inject(AdminApi);
  protected readonly today = rxResource({ stream: () => this.api.getToday() });
  protected readonly error = computed(() =>
    this.today.error() ? toApiError(this.today.error()).message : null,
  );

  protected readonly solveRate = computed(() => {
    const summary = this.today.value()?.summary;
    return summary && summary.players > 0
      ? Math.round((100 * summary.solved) / summary.players)
      : null;
  });
}
