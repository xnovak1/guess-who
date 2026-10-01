import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthStore } from '@core/auth/auth.store';
import { StatsStore } from '../data/stats.store';

/** Frame of the account pages: a top bar on phones, a navigation column on wide screens. */
@Component({
  selector: 'app-account-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './account-shell.html',
  styleUrl: './account-shell.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [StatsStore],
})
export class AccountShell {
  protected readonly auth = inject(AuthStore);
  private readonly router = inject(Router);

  constructor() {
    // Logging out (here or in another place) leaves the account pages.
    effect(() => {
      if (!this.auth.signedIn()) {
        void this.router.navigateByUrl('/');
      }
    });
  }

  protected logout(): Promise<void> {
    return this.auth.logout();
  }
}
