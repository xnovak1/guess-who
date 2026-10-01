import { Answer, GameState } from './game.models';

const ANSWER_SQUARES: Record<Answer, string> = {
  Yes: '🟩',
  No: '🟥',
  DontKnow: '⬜',
  Correct: '🟨',
};

const SQUARES_PER_LINE = 10;

/**
 * Spoiler-free summary of a game: the date, the question count and one square per answer in the order asked.
 * Questions and the person's name are left out so the text can be posted anywhere.
 */
export function buildShareText(game: GameState, url: string): string {
  const squares = [...game.questions].reverse().map((q) => ANSWER_SQUARES[q.answer]);
  const lines: string[] = [];
  for (let i = 0; i < squares.length; i += SQUARES_PER_LINE) {
    lines.push(squares.slice(i, i + SQUARES_PER_LINE).join(''));
  }

  const count = game.questions.length;
  const outcome =
    game.progress === 'Solved'
      ? `Solved in ${count} ${count === 1 ? 'question' : 'questions'}`
      : `Still guessing after ${count} ${count === 1 ? 'question' : 'questions'}`;

  return [`Guess Who · ${game.date}`, outcome, ...lines, url].join('\n');
}

export type ShareResult = 'shared' | 'copied' | 'failed';

/** Opens the native share sheet when there is one, otherwise copies the text to the clipboard. */
export async function shareText(text: string, nav: Navigator = navigator): Promise<ShareResult> {
  if (typeof nav.share === 'function') {
    try {
      await nav.share({ text });
      return 'shared';
    } catch (error) {
      if (error instanceof DOMException && error.name === 'AbortError') {
        return 'shared';
      }
      // Fall through to the clipboard, e.g. when sharing is not allowed here.
    }
  }

  try {
    await nav.clipboard.writeText(text);
    return 'copied';
  } catch {
    return 'failed';
  }
}
