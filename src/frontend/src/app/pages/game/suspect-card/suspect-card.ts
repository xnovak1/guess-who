import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { Question, Solution } from '../data/game.models';

/**
 * Today's person as a case file: the portrait (a mystery until solved), how many questions are
 * used, and what the answers so far have confirmed or ruled out.
 */
@Component({
  selector: 'app-suspect-card',
  templateUrl: './suspect-card.html',
  styleUrl: './suspect-card.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[class.solved]': '!!solution()',
    '[class.thinking]': 'thinking()',
  },
})
export class SuspectCard {
  /** ISO date (yyyy-MM-dd). */
  readonly date = input.required<string>();
  /** Newest first, as the API returns them. */
  readonly questions = input.required<readonly Question[]>();
  readonly questionLimit = input.required<number>();
  readonly solution = input<Solution | null>(null);
  readonly thinking = input(false);
  readonly rulesRequested = output<void>();

  /** The clue board starts open where there is room for it next to the conversation. */
  protected readonly cluesOpen =
    typeof matchMedia === 'function' && matchMedia('(min-width: 960px)').matches;
  protected readonly dateLabel = computed(() =>
    new Date(`${this.date()}T00:00:00Z`).toLocaleDateString('en-US', {
      weekday: 'long',
      month: 'long',
      day: 'numeric',
      timeZone: 'UTC',
    }),
  );
  protected readonly used = computed(() => this.questions().length);
  protected readonly left = computed(() => Math.max(0, this.questionLimit() - this.used()));
  protected readonly percent = computed(() =>
    this.questionLimit() > 0 ? Math.min(100, (this.used() / this.questionLimit()) * 100) : 0,
  );
  protected readonly confirmed = computed(() => this.questions().filter((q) => q.answer === 'Yes'));
  protected readonly ruledOut = computed(() => this.questions().filter((q) => q.answer === 'No'));
  protected readonly clueCount = computed(() => this.confirmed().length + this.ruledOut().length);
}
