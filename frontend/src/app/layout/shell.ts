import { Component, DestroyRef, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthStore } from '../core/auth/auth.store';
import { NotificationService } from '../core/notifications/notification.service';
import { RealtimeService } from '../core/realtime/realtime.service';
import { ThemeService } from '../core/theme/theme.service';
import { AccountsStore } from '../features/accounts/data/accounts.store';
import { NotificationsStore } from '../features/notifications/data/notifications.store';
import { HasRoleDirective } from '../shared/directives/has-role.directive';

/**
 * Casca da área logada: cabeçalho + navegação + <router-outlet>.
 * Mobile-first: no celular a navegação é uma barra inferior (como apps de banco);
 * a partir do breakpoint md vira uma barra lateral.
 *
 * Também é dona da conexão em tempo real: o Shell só existe com o usuário logado, então
 * conectar na criação e desconectar na destruição acompanha a sessão sem código extra.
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
  protected readonly notifications = inject(NotificationsStore);
  private readonly accounts = inject(AccountsStore);
  private readonly realtime = inject(RealtimeService);
  private readonly toasts = inject(NotificationService);

  constructor() {
    void this.notifications.load();
    this.realtime.connect();

    // Push: entra na central e aparece como toast (só se for nova: o mesmo aviso pode chegar duas vezes)
    this.realtime.notifications$.pipe(takeUntilDestroyed()).subscribe((notification) => {
      if (!this.notifications.receive(notification)) return;
      const text = `${notification.title}. ${notification.message}`;
      if (notification.kind === 'transfer_rejected') this.toasts.error(text);
      else this.toasts.success(text);
    });

    // Voltou depois de uma queda: busca o que pode ter chegado enquanto estava desconectado
    this.realtime.reconnected$
      .pipe(takeUntilDestroyed())
      .subscribe(() => void this.notifications.load());

    inject(DestroyRef).onDestroy(() => void this.realtime.disconnect());
  }

  /** Limpa os dados da tela e vai ao Keycloak encerrar a sessão; ele devolve o usuário em /login. */
  protected logout(): void {
    this.accounts.reset();
    this.notifications.reset();
    void this.realtime.disconnect();
    this.auth.logout();
  }
}
