import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthStore } from '@core/auth/auth.store';
import { Avatar } from '@shared/ui/avatar/avatar';
import { Modal } from '@shared/ui/modal/modal';
import { GameStore } from '../data/game.store';
import { HowToPlay } from '../how-to-play/how-to-play';
import { NextPuzzle } from '../next-puzzle/next-puzzle';
import { ProgressMeter } from '../progress-meter/progress-meter';
import { QuestionHistory } from '../question-history/question-history';
import { QuestionInput } from '../question-input/question-input';
import { RevealModal } from '../reveal-modal/reveal-modal';
import { StarterQuestions } from '../starter-questions/starter-questions';

@Component({
  selector: 'app-game-page',
  imports: [
    RouterLink,
    Avatar,
    Modal,
    HowToPlay,
    NextPuzzle,
    ProgressMeter,
    QuestionInput,
    QuestionHistory,
    RevealModal,
    StarterQuestions,
  ],
  templateUrl: './game-page.html',
  styleUrl: './game-page.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [GameStore],
})
export class GamePage {
  protected readonly store = inject(GameStore);
  protected readonly auth = inject(AuthStore);
  protected readonly rulesOpen = signal(false);

  /** Nothing asked yet: the rules take the place of the empty history. */
  protected readonly firstVisit = computed(
    () => this.store.questionCount() === 0 && this.store.pendingQuestion() === null,
  );

  protected askStarter(question: string): void {
    this.store.setDraft(question);
    this.store.ask();
  }

  protected signUp(): void {
    this.store.closeReveal();
    this.auth.openDialog('signup');
  }
}
