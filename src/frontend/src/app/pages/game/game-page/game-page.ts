import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Avatar } from '@shared/ui/avatar/avatar';
import { GameStore } from '../data/game.store';
import { QuestionHistory } from '../question-history/question-history';
import { QuestionInput } from '../question-input/question-input';
import { RevealModal } from '../reveal-modal/reveal-modal';

@Component({
  selector: 'app-game-page',
  imports: [Avatar, QuestionInput, QuestionHistory, RevealModal],
  templateUrl: './game-page.html',
  styleUrl: './game-page.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [GameStore],
})
export class GamePage {
  protected readonly store = inject(GameStore);
}
