import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** Circular avatar: a "?" while the person is hidden, their photo once revealed. */
@Component({
  selector: 'app-avatar',
  templateUrl: './avatar.html',
  styleUrl: './avatar.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[class.revealed]': 'revealed()',
    '[class.thinking]': 'thinking() && !revealed()',
  },
})
export class Avatar {
  readonly imageUrl = input<string | null>(null);
  readonly name = input<string | null>(null);
  /** Pulses the ring while the game works out an answer. */
  readonly thinking = input(false);

  protected readonly revealed = computed(() => !!this.imageUrl());
}
