import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthStore } from '@core/auth/auth.store';

/** Frame of the admin dashboard: title and the tab bar. */
@Component({
  selector: 'app-admin-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './admin-shell.html',
  styleUrl: './admin-shell.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AdminShell {
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);

  protected readonly tabs = [
    { path: 'today', label: 'Today' },
    { path: 'people', label: 'People' },
    { path: 'games', label: 'Games' },
    { path: 'stats', label: 'Statistics' },
  ] as const;

  constructor() {
    // Logging out (or losing the role) leaves the admin pages.
    effect(() => {
      if (!this.auth.isAdmin()) {
        void this.router.navigateByUrl('/');
      }
    });
  }
}
