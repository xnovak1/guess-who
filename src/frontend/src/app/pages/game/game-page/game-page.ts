import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthStore } from '@core/auth/auth.store';
import { Avatar } from '@shared/ui/avatar/avatar';
import { Modal } from '@shared/ui/modal/modal';
import { GameStore } from '../data/game.store';
import { HowToPlay } from '../how-to-play/how-to-play';
import { QuestionHistory } from '../question-history/question-history';
import { QuestionInput } from '../question-input/question-input';
import { RevealModal } from '../reveal-modal/reveal-modal';

@Component({
  selector: 'app-game-page',
  imports: [RouterLink, Avatar, Modal, HowToPlay, QuestionInput, QuestionHistory, RevealModal],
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

  protected signUp(): void {
    this.store.closeReveal();
    this.auth.openDialog('signup');
  }
}
