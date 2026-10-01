import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { DayOutcome, PlayerStats } from '@core/stats/stats.models';

const OUTCOME_LABELS: Record<DayOutcome, string> = {
  Solved: 'Solved',
  Unsolved: 'Not solved',
  None: 'Not played',
};

/** Stat cards, the questions-to-solve distribution and the last 14 days. */
@Component({
  selector: 'app-my-stats',
  templateUrl: './my-stats.html',
  styleUrl: './my-stats.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MyStats {
  readonly stats = input<PlayerStats | null>(null);
  readonly loading = input(false);

  protected readonly cards = computed(() => {
    const stats = this.stats();
    if (!stats) {
      return [];
    }
    return [
      { value: `${stats.played}`, label: 'played' },
      { value: `${stats.winRate}%`, label: 'solved' },
      { value: `${stats.currentStreak}`, label: 'current streak' },
      {
        value: stats.averageQuestions === null ? '–' : `${stats.averageQuestions}`,
        label: 'avg questions',
      },
    ];
  });

  /** Bars scaled to the largest bucket; the most common bucket is highlighted. */
  protected readonly bars = computed(() => {
    const buckets = this.stats()?.distribution ?? [];
    const max = Math.max(0, ...buckets.map((b) => b.count));
    return buckets.map((bucket) => ({
      ...bucket,
      percent: max === 0 ? 0 : Math.round((100 * bucket.count) / max),
      top: max > 0 && bucket.count === max,
    }));
  });

  protected readonly days = computed(() => {
    const days = this.stats()?.recentDays ?? [];
    return days.map((day, index) => ({
      ...day,
      today: index === days.length - 1,
      label: `${formatDate(day.date)}: ${OUTCOME_LABELS[day.outcome]}`,
    }));
  });
}

function formatDate(isoDate: string): string {
  const [year, month, day] = isoDate.split('-').map(Number);
  return new Date(Date.UTC(year, month - 1, day)).toLocaleDateString(undefined, {
    month: 'short',
    day: 'numeric',
    timeZone: 'UTC',
  });
}
