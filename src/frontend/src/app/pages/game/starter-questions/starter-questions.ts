import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

/** Broad first questions; picking one asks it straight away. */
export const STARTER_QUESTIONS: readonly string[] = [
  'Are they a woman?',
  'Are they from Europe?',
  'Are they an actor?',
  'Born before 1950?',
];

@Component({
  selector: 'app-starter-questions',
  templateUrl: './starter-questions.html',
  styleUrl: './starter-questions.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StarterQuestions {
  readonly disabled = input(false);
  readonly picked = output<string>();

  protected readonly questions = STARTER_QUESTIONS;
}
