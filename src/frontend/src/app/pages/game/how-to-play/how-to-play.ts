import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { AnswerBadge } from '@shared/ui/answer-badge/answer-badge';

/** The rules in three steps, for players who don't know the game yet. */
@Component({
  selector: 'app-how-to-play',
  imports: [AnswerBadge],
  templateUrl: './how-to-play.html',
  styleUrl: './how-to-play.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HowToPlay {
  /** How many questions a player may ask a day. */
  readonly questionLimit = input.required<number>();
  readonly signedIn = input(false);
}
