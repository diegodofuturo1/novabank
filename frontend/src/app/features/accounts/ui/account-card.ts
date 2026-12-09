import { Component, input } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import type { Account } from '../../../core/api/accounts.models';
import { AccountStatusPipe } from '../../../shared/pipes/account-status.pipe';
import { BrlPipe } from '../../../shared/pipes/brl.pipe';

/**
 * Componente de apresentação ("dumb"): só recebe dados por input() e desenha.
 * Não injeta store nem API, então é trivial de testar e reutilizar.
 */
@Component({
  selector: 'app-account-card',
  imports: [RouterLink, DatePipe, BrlPipe, AccountStatusPipe],
  template: `
    @let a = account();
    <article class="card account" [attr.aria-labelledby]="'acc-' + a.id">
      <header class="account__header">
        <h2 class="account__title" [id]="'acc-' + a.id">Conta corrente</h2>
        <span
          class="badge"
          [class.badge--success]="a.status === 'Active'"
          [class.badge--danger]="a.status !== 'Active'"
        >
          {{ a.status | accountStatus }}
        </span>
      </header>

      <p class="account__label">Saldo disponível</p>
      <p class="account__balance tabular">{{ a.balance | brl }}</p>

      <dl class="account__meta">
        <div>
          <dt>Agência</dt>
          <dd class="mono">{{ a.branch }}</dd>
        </div>
        <div>
          <dt>Conta</dt>
          <dd class="mono">{{ a.number }}</dd>
        </div>
        <div>
          <dt>Aberta em</dt>
          <dd>{{ a.openedAt | date: 'shortDate' }}</dd>
        </div>
      </dl>

      <footer class="card__footer">
        <a class="btn btn--primary" [routerLink]="['/contas', a.id]">Depositar ou sacar</a>
      </footer>
    </article>
  `,
  styleUrl: './account-card.scss',
})
export class AccountCard {
  readonly account = input.required<Account>();
}
