import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthStore } from '@core/auth/auth.store';
import { Modal } from '@shared/ui/modal/modal';
import { Conversation } from '../conversation/conversation';
import { GameStore } from '../data/game.store';
import { HowToPlay } from '../how-to-play/how-to-play';
import { NextPuzzle } from '../next-puzzle/next-puzzle';
import { QuestionInput } from '../question-input/question-input';
import { RevealModal } from '../reveal-modal/reveal-modal';
import { SuspectCard } from '../suspect-card/suspect-card';

@Component({
  selector: 'app-game-page',
  imports: [
    RouterLink,
    Modal,
    Conversation,
    HowToPlay,
    NextPuzzle,
    QuestionInput,
    RevealModal,
    SuspectCard,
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

  /** Nothing asked yet: the conversation offers starter questions. */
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
