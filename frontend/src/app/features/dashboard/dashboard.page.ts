import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthStore } from '../../core/auth/auth.store';
import { AccountsStore } from '../accounts/data/accounts.store';
import { AccountCard } from '../accounts/ui/account-card';
import { BrlPipe } from '../../shared/pipes/brl.pipe';
import { CpfPipe } from '../../shared/pipes/cpf.pipe';
import { Roadmap } from './roadmap';

/** Página "inteligente" (smart): conversa com os stores e repassa dados para componentes de apresentação. */
@Component({
  selector: 'app-dashboard-page',
  imports: [RouterLink, AccountCard, BrlPipe, CpfPipe, Roadmap],
  templateUrl: './dashboard.page.html',
  styleUrl: './dashboard.page.scss',
})
export default class DashboardPage {
  protected readonly auth = inject(AuthStore);
  protected readonly accounts = inject(AccountsStore);

  protected readonly greeting = computed(() => {
    const hour = new Date().getHours();
    if (hour < 12) return 'Bom dia';
    if (hour < 18) return 'Boa tarde';
    return 'Boa noite';
  });

  constructor() {
    // rxMethod aceita um signal: se o CPF da sessão mudar, recarrega sozinho.
    this.accounts.loadByCpf(computed(() => this.auth.session()?.cpf ?? ''));
  }
}
