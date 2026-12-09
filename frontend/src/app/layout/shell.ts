import { Component, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthStore } from '../core/auth/auth.store';
import { ThemeService } from '../core/theme/theme.service';
import { AccountsStore } from '../features/accounts/data/accounts.store';
import { HasRoleDirective } from '../shared/directives/has-role.directive';

/**
 * Casca da área logada: cabeçalho + navegação + <router-outlet>.
 * Mobile-first: no celular a navegação é uma barra inferior (como apps de banco);
 * a partir do breakpoint md vira uma barra lateral.
 */
@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, HasRoleDirective],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
})
export class Shell {
  protected readonly auth = inject(AuthStore);
  protected readonly theme = inject(ThemeService);
  private readonly accounts = inject(AccountsStore);
  private readonly router = inject(Router);

  protected logout(): void {
    this.auth.logout();
    this.accounts.reset();
    void this.router.navigate(['/login']);
  }
}
