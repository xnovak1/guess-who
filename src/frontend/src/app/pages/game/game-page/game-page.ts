import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthStore } from '@core/auth/auth.store';
import { Avatar } from '@shared/ui/avatar/avatar';
import { GameStore } from '../data/game.store';
import { QuestionHistory } from '../question-history/question-history';
import { QuestionInput } from '../question-input/question-input';
import { RevealModal } from '../reveal-modal/reveal-modal';

@Component({
  selector: 'app-game-page',
  imports: [RouterLink, Avatar, QuestionInput, QuestionHistory, RevealModal],
  templateUrl: './game-page.html',
  styleUrl: './game-page.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [GameStore],
})
export class GamePage {
  protected readonly store = inject(GameStore);
  protected readonly auth = inject(AuthStore);

  protected signUp(): void {
    this.store.closeReveal();
    this.auth.openDialog('signup');
  }
}
