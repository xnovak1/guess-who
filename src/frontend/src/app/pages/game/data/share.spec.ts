import { buildShareText, shareText } from './share';
import { gameState } from './game.testing';

describe('buildShareText', () => {
  it('lists one square per answer in the order asked, without questions or the name', () => {
    const text = buildShareText(
      gameState([
        ['Is she alive?', 'No'],
        ['Is she a scientist?', 'Yes'],
        ['Born before 1900?', 'DontKnow'],
        ['Is it Marie Curie?', 'Correct'],
      ]),
      'https://guess.example',
    );

    expect(text).toBe(
      'Guess Who · 2026-10-01\nSolved in 4 questions\n🟥🟩⬜🟨\nhttps://guess.example',
    );
    expect(text).not.toContain('Curie');
  });

  it('wraps the squares every ten answers', () => {
    const answers = Array.from({ length: 12 }, (_, i) => [`Q${i}?`, 'No'] as [string, 'No']);

    const lines = buildShareText(gameState(answers), 'u').split('\n');

    expect(lines[1]).toBe('Still guessing after 12 questions');
    expect(lines[2]).toBe('🟥'.repeat(10));
    expect(lines[3]).toBe('🟥'.repeat(2));
  });

  it('uses the singular for a single question', () => {
    expect(buildShareText(gameState([['Marie Curie', 'Correct']]), 'u')).toContain(
      'Solved in 1 question\n',
    );
  });
});

describe('shareText', () => {
  it('uses the native share sheet when available', async () => {
    const share = vi.fn().mockResolvedValue(undefined);
    const writeText = vi.fn();

    const result = await shareText('hi', {
      share,
      clipboard: { writeText },
    } as unknown as Navigator);

    expect(result).toBe('shared');
    expect(share).toHaveBeenCalledWith({ text: 'hi' });
    expect(writeText).not.toHaveBeenCalled();
  });

  it('treats a dismissed share sheet as done', async () => {
    const share = vi.fn().mockRejectedValue(new DOMException('cancelled', 'AbortError'));

    expect(await shareText('hi', { share } as unknown as Navigator)).toBe('shared');
  });

  it('falls back to the clipboard', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);

    expect(await shareText('hi', { clipboard: { writeText } } as unknown as Navigator)).toBe(
      'copied',
    );
    expect(writeText).toHaveBeenCalledWith('hi');
  });

  it('reports a failure when nothing works', async () => {
    const writeText = vi.fn().mockRejectedValue(new Error('denied'));

    expect(await shareText('hi', { clipboard: { writeText } } as unknown as Navigator)).toBe(
      'failed',
    );
  });
});
