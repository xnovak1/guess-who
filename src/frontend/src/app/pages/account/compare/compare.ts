import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { Comparison, ComparisonPeriod, LeaderboardEntry } from '@core/stats/stats.models';
import { SupporterBadge } from '@shared/ui/supporter-badge/supporter-badge';

const PERIODS: readonly { value: ComparisonPeriod; label: string; phrase: string }[] = [
  { value: 'Today', label: 'Today', phrase: 'today' },
  { value: 'Week', label: 'This week', phrase: 'this week' },
  { value: 'All', label: 'All time', phrase: 'of all time' },
];

/** Period chips, the "faster than" percentile and the leaderboard (1h). */
@Component({
  selector: 'app-compare',
  imports: [SupporterBadge],
  templateUrl: './compare.html',
  styleUrl: './compare.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Compare {
  readonly comparison = input<Comparison | null>(null);
  readonly period = input<ComparisonPeriod>('Today');
  readonly loading = input(false);
  readonly periodChange = output<ComparisonPeriod>();

  protected readonly periods = PERIODS;
  protected readonly phrase = computed(
    () => PERIODS.find((p) => p.value === this.period())?.phrase ?? '',
  );

  /** The leaderboard, plus your own row after a gap when you are outside it. */
  protected readonly rows = computed(() => {
    const comparison = this.comparison();
    if (!comparison) {
      return { top: [] as readonly LeaderboardEntry[], you: null as LeaderboardEntry | null };
    }
    const youListed = comparison.leaderboard.some((e) => e.isYou);
    return { top: comparison.leaderboard, you: youListed ? null : comparison.you };
  });

  protected score(entry: LeaderboardEntry): string {
    return Number.isInteger(entry.score) ? `${entry.score}` : entry.score.toFixed(1);
  }
}
