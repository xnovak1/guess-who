/** Mirrors the backend `/api/auth` contract. */

export interface User {
  readonly id: string;
  readonly username: string;
  readonly roles: readonly string[];
  /** Has donated; shown as a supporter badge. */
  readonly isSupporter: boolean;
}

export interface Session {
  /** `null` for anonymous visitors. */
  readonly user: User | null;
}

export interface Credentials {
  readonly username: string;
  readonly password: string;
}

export const USERNAME_MIN_LENGTH = 3;
export const USERNAME_MAX_LENGTH = 20;
export const PASSWORD_MIN_LENGTH = 8;
export const PASSWORD_MAX_LENGTH = 128;
const USERNAME_PATTERN = /^[A-Za-z0-9._-]+$/;

/** The rules the backend enforces, checked before sending. Returns a message, or `null` when valid. */
export function usernameProblem(username: string): string | null {
  const value = username.trim();
  if (value.length < USERNAME_MIN_LENGTH || value.length > USERNAME_MAX_LENGTH) {
    return `Use ${USERNAME_MIN_LENGTH}–${USERNAME_MAX_LENGTH} characters.`;
  }
  return USERNAME_PATTERN.test(value)
    ? null
    : 'Use only letters, digits, dots, dashes and underscores.';
}

export function passwordProblem(password: string): string | null {
  if (password.length < PASSWORD_MIN_LENGTH) {
    return `Use at least ${PASSWORD_MIN_LENGTH} characters.`;
  }
  return password.length > PASSWORD_MAX_LENGTH
    ? `Use at most ${PASSWORD_MAX_LENGTH} characters.`
    : null;
}
