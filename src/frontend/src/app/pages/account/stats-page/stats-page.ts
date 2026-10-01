import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { StatsStore } from '../data/stats.store';
import { Compare } from '../compare/compare';
import { MyStats } from '../my-stats/my-stats';

/**
 * My stats and the comparison with others. Phones show one at a time behind a segmented control (1g, 1h);
 * wide screens show both side by side (1i).
 */
@Component({
  selector: 'app-stats-page',
  imports: [RouterLink, MyStats, Compare],
  templateUrl: './stats-page.html',
  styleUrl: './stats-page.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatsPage {
  /** Which section phones show; set from the route. */
  readonly view = input<'mine' | 'compare'>('mine');

  protected readonly stats = inject(StatsStore);
}
