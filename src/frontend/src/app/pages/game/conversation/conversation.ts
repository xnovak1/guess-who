import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterRenderEffect,
  computed,
  inject,
  input,
  output,
} from '@angular/core';
import { Answer, Question, Solution } from '../data/game.models';

/** Broad first questions offered as quick replies; picking one asks it straight away. */
export const STARTER_QUESTIONS: readonly string[] = [
  'Are they alive?',
  'Are they a woman?',
  'Are they an actor?',
  'Born before 1950?',
];

const REPLIES: Record<Answer, string> = {
  Yes: 'Yes.',
  No: 'No.',
  DontKnow: "I don't know.",
  Correct: 'Correct!',
};

/** The game as a chat with the hidden person: your questions on the right, their answers on the left. */
@Component({
  selector: 'app-conversation',
  templateUrl: './conversation.html',
  styleUrl: './conversation.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Conversation {
  /** Newest first, as the API returns them. */
  readonly questions = input.required<readonly Question[]>();
  readonly pendingQuestion = input<string | null>(null);
  readonly solution = input<Solution | null>(null);
  readonly questionLimit = input(0);
  /** Show the starter quick replies. */
  readonly offerStarters = input(false);
  readonly starterPicked = output<string>();

  protected readonly starters = STARTER_QUESTIONS;
  protected readonly replies = REPLIES;
  /** Chat order: oldest at the top. */
  protected readonly exchanges = computed(() => [...this.questions()].reverse());

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private seen = -1;

  constructor() {
    // Keep the newest message in view as the conversation grows (not on the first render).
    afterRenderEffect(() => {
      const size = this.questions().length + (this.pendingQuestion() ? 1 : 0);
      if (this.seen >= 0 && size !== this.seen) {
        this.host.nativeElement.lastElementChild?.lastElementChild?.scrollIntoView?.({
          block: 'nearest',
          behavior: 'smooth',
        });
      }
      this.seen = size;
    });
  }
}
