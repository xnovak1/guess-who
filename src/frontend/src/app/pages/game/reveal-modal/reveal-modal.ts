import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Modal } from '@shared/ui/modal/modal';
import { SolvedSummary } from '../data/game.store';
import { GameState } from '../data/game.models';
import { ShareResult, buildShareText, shareText } from '../data/share';

/** Celebration shown after the correct guess: the face, the name and the day's numbers. */
@Component({
  selector: 'app-reveal-modal',
  imports: [Modal, RouterLink],
  templateUrl: './reveal-modal.html',
  styleUrl: './reveal-modal.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RevealModal {
  readonly game = input.required<GameState>();
  readonly open = input(false);
  /** Anonymous players are invited to sign up, which keeps today's result. */
  readonly signedIn = input(false);
  /** Streak and today's standing of a signed-in player, when known. */
  readonly summary = input<SolvedSummary | null>(null);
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
