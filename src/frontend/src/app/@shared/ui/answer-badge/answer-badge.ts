import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

export type BadgeAnswer = 'Yes' | 'No' | 'DontKnow' | 'Correct';

const LABELS: Record<BadgeAnswer, string> = {
  Yes: 'Yes',
  No: 'No',
  DontKnow: "Don't know",
  Correct: 'Correct',
};

/** Tinted pill showing an answer; without an answer it shows a "thinking" placeholder. */
@Component({
  selector: 'app-answer-badge',
  templateUrl: './answer-badge.html',
  styleUrl: './answer-badge.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[class]': 'variant()',
  },
})
export class AnswerBadge {
  readonly answer = input<BadgeAnswer | null>(null);

  protected readonly label = computed(() => {
    const answer = this.answer();
    return answer ? LABELS[answer] : '';
  });

  protected readonly variant = computed(() => {
    switch (this.answer()) {
      case 'Yes':
        return 'yes';
      case 'No':
        return 'no';
      case 'Correct':
        return 'correct';
      case 'DontKnow':
        return 'idk';
      default:
        return 'pending';
    }
  });
}
