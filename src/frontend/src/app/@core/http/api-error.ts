import { HttpErrorResponse } from '@angular/common/http';

/** An API failure reduced to what the UI needs: the problem `code` and a message fit for players. */
export interface ApiError {
  readonly status: number;
  readonly code: string | null;
  readonly message: string;
}

interface ProblemDetails {
  readonly detail?: unknown;
  readonly code?: unknown;
}

/** Turns an HTTP failure (RFC 9457 problem details from the backend, or a network error) into an {@link ApiError}. */
export function toApiError(error: unknown): ApiError {
  if (!(error instanceof HttpErrorResponse)) {
    return { status: 0, code: null, message: 'Something went wrong. Please try again.' };
  }

  const problem = (
    typeof error.error === 'object' && error.error !== null ? error.error : {}
  ) as ProblemDetails;
  const code = typeof problem.code === 'string' ? problem.code : null;
  const detail =
    typeof problem.detail === 'string' && problem.detail.trim() ? problem.detail : null;

  return { status: error.status, code, message: detail ?? fallbackMessage(error.status) };
}

function fallbackMessage(status: number): string {
  switch (status) {
    case 0:
      return "Can't reach the server. Check your connection and try again.";
    case 429:
      return 'Slow down a little — too many questions in a short time.';
    case 503:
      return 'The game is temporarily unavailable. Please try again later.';
    default:
      return 'Something went wrong. Please try again.';
  }
}
