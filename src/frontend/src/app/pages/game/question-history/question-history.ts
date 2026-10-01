import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { AnswerBadge } from '@shared/ui/answer-badge/answer-badge';
import { Question } from '../data/game.models';

/** The questions asked so far, newest first, with an optional row for the one being answered. */
@Component({
  selector: 'app-question-history',
  imports: [AnswerBadge],
  templateUrl: './question-history.html',
  styleUrl: './question-history.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuestionHistory {
  readonly questions = input.required<readonly Question[]>();
  readonly pendingQuestion = input<string | null>(null);
}
