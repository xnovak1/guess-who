import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Modal } from '@shared/ui/modal/modal';
import { AuthDialog as Mode, AuthStore } from '../auth.store';
import { passwordProblem, usernameProblem } from '../auth.models';

/** Sign-up and log-in forms: a bottom sheet on phones, a centered dialog on wider screens. */
@Component({
  selector: 'app-auth-dialog',
  imports: [Modal],
  templateUrl: './auth-dialog.html',
  styleUrl: './auth-dialog.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AuthDialog {
  protected readonly auth = inject(AuthStore);

  protected readonly username = signal('');
  protected readonly password = signal('');
  protected readonly repeat = signal('');
  /** Field errors appear only after the first submit attempt. */
  protected readonly submitted = signal(false);

  protected readonly mode = computed<Mode>(() => this.auth.dialog() ?? 'signup');
  protected readonly signup = computed(() => this.mode() === 'signup');

  protected readonly usernameError = computed(() =>
    this.submitted()
      ? this.signup()
        ? usernameProblem(this.username())
        : required(this.username())
      : null,
  );
  protected readonly passwordError = computed(() =>
    this.submitted()
      ? this.signup()
        ? passwordProblem(this.password())
        : required(this.password())
      : null,
  );
  protected readonly repeatError = computed(() =>
    this.submitted() && this.signup() && this.repeat() !== this.password()
      ? "The passwords don't match."
      : null,
  );

  protected value(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected switchTo(mode: Mode): void {
    this.submitted.set(false);
    this.repeat.set('');
    this.auth.openDialog(mode);
  }

  protected async submit(event: Event): Promise<void> {
    event.preventDefault();
    this.submitted.set(true);
    if (this.usernameError() || this.passwordError() || this.repeatError() || this.auth.pending()) {
      return;
    }

    const credentials = { username: this.username().trim(), password: this.password() };
    const ok = this.signup()
      ? await this.auth.register(credentials)
      : await this.auth.login(credentials);
    if (ok) {
      this.reset();
    }
  }

  protected close(): void {
    this.auth.closeDialog();
    if (!this.auth.dialog()) {
      this.reset();
    }
  }

  private reset(): void {
    this.password.set('');
    this.repeat.set('');
    this.submitted.set(false);
  }
}

function required(value: string): string | null {
  return value.trim() ? null : 'Required.';
}
