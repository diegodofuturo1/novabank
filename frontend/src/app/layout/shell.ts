import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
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

  /** Limpa os dados da tela e vai ao Keycloak encerrar a sessão; ele devolve o usuário em /login. */
  protected logout(): void {
    this.accounts.reset();
    this.auth.logout();
  }
}
