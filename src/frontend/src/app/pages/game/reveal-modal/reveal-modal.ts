import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { Modal } from '@shared/ui/modal/modal';
import { GameState } from '../data/game.models';
import { ShareResult, buildShareText, shareText } from '../data/share';

/** Celebration shown after the correct guess: the face, the name and the day's numbers. */
@Component({
  selector: 'app-reveal-modal',
  imports: [Modal],
  templateUrl: './reveal-modal.html',
  styleUrl: './reveal-modal.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RevealModal {
  readonly game = input.required<GameState>();
  readonly open = input(false);
  /** Anonymous players are invited to sign up, which keeps today's result. */
  readonly signedIn = input(false);
  readonly closed = output<void>();
  readonly signUp = output<void>();

  protected readonly solution = computed(() => this.game().solution);
  protected readonly questionCount = computed(() => this.game().questions.length);
  protected readonly shareResult = signal<ShareResult | null>(null);

  protected async share(): Promise<void> {
    const text = buildShareText(this.game(), location.origin);
    this.shareResult.set(await shareText(text));
  }

  protected close(): void {
    this.shareResult.set(null);
    this.closed.emit();
  }
}
