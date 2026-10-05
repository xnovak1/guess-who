import { formatCountdown, untilNextPuzzle } from './next-puzzle';

describe('NextPuzzle', () => {
  it('counts down to the next UTC midnight', () => {
    const now = Date.UTC(2026, 9, 5, 18, 52, 51);

    expect(formatCountdown(untilNextPuzzle(now))).toBe('05:07:09');
  });

  it('shows a full day right after midnight', () => {
    expect(formatCountdown(untilNextPuzzle(Date.UTC(2026, 9, 5)))).toBe('24:00:00');
  });
});
