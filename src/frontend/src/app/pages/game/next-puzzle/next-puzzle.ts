import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';

const DAY_MS = 24 * 60 * 60 * 1000;

/** Milliseconds until the next UTC midnight, when the backend switches to the next person. */
export function untilNextPuzzle(now: number): number {
  return DAY_MS - (now % DAY_MS);
}

/** "05:07:09" */
export function formatCountdown(ms: number): string {
  const total = Math.max(0, Math.floor(ms / 1000));
  const parts = [Math.floor(total / 3600), Math.floor((total % 3600) / 60), total % 60];
  return parts.map((part) => String(part).padStart(2, '0')).join(':');
}

/** Live countdown to tomorrow's person. */
@Component({
  selector: 'app-next-puzzle',
  templateUrl: './next-puzzle.html',
  styleUrl: './next-puzzle.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NextPuzzle {
  private readonly now = signal(Date.now());
  protected readonly countdown = computed(() => formatCountdown(untilNextPuzzle(this.now())));

  constructor() {
    const timer = setInterval(() => this.now.set(Date.now()), 1000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }
}
