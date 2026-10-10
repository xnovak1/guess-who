import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** How many of today's questions are used: a counter and a thin bar that turns accent near the end. */
@Component({
  selector: 'app-progress-meter',
  templateUrl: './progress-meter.html',
  styleUrl: './progress-meter.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[class.low]': 'low()',
  },
})
export class ProgressMeter {
  readonly used = input.required<number>();
  readonly limit = input.required<number>();

  protected readonly left = computed(() => Math.max(0, this.limit() - this.used()));
  protected readonly percent = computed(() =>
    this.limit() > 0 ? Math.min(100, (this.used() / this.limit()) * 100) : 0,
  );
  /** Five or fewer left. */
  protected readonly low = computed(() => this.left() <= 5);
}
