import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthApi } from '@core/auth/auth-api';
import { passwordProblem } from '@core/auth/auth.models';
import { toApiError } from '@core/http/api-error';

@Component({
  selector: 'app-password-page',
  templateUrl: './password-page.html',
  styleUrl: './password-page.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PasswordPage {
  private readonly api = inject(AuthApi);

  protected readonly current = signal('');
  protected readonly next = signal('');
  protected readonly repeat = signal('');
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly done = signal(false);

  protected value(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected async submit(event: Event): Promise<void> {
    event.preventDefault();
    this.done.set(false);

    const problem = !this.current()
      ? 'Enter your current password.'
      : (passwordProblem(this.next()) ??
        (this.next() !== this.repeat() ? "The new passwords don't match." : null));
    this.error.set(problem);
    if (problem || this.pending()) {
      return;
    }

    this.pending.set(true);
    try {
      await firstValueFrom(this.api.changePassword(this.current(), this.next()));
      this.current.set('');
      this.next.set('');
      this.repeat.set('');
      this.done.set(true);
    } catch (error) {
      this.error.set(toApiError(error).message);
    } finally {
      this.pending.set(false);
    }
  }
}
