import { ChangeDetectionStrategy, Component } from '@angular/core';
import { Avatar } from '@shared/ui/avatar/avatar';

@Component({
  selector: 'app-game-page',
  imports: [Avatar],
  templateUrl: './game-page.html',
  styleUrl: './game-page.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GamePage {}
