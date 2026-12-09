import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { ApiError } from '../../../core/api/api-error';
import { AccountStatusPipe } from '../../../shared/pipes/account-status.pipe';
import { BrlPipe } from '../../../shared/pipes/brl.pipe';
import { CpfPipe } from '../../../shared/pipes/cpf.pipe';
import { AccountsStore } from '../data/accounts.store';
import { AccountOperations } from './account-operations';

@Component({
  selector: 'app-account-detail-page',
  imports: [RouterLink, DatePipe, BrlPipe, CpfPipe, AccountStatusPipe, AccountOperations],
  templateUrl: './account-detail.page.html',
})
export default class AccountDetailPage {
  private readonly store = inject(AccountsStore);

  /** Parâmetro :id da rota, entregue como input (withComponentInputBinding). */
  readonly id = input.required<string>();

  /** Lê do store: quando um depósito atualiza o saldo, esta tela reflete sozinha. */
  protected readonly account = computed(() => this.store.entityMap()[this.id()]);
  protected readonly state = signal<'loading' | 'ready' | 'not-found' | 'error'>('loading');

  constructor() {
    // Busca dados frescos sempre que o id muda. untracked: o que acontece dentro de load()
    // (escrever em signals do store) não deve virar dependência deste effect.
    effect(() => {
      const id = this.id();
      untracked(() => void this.load(id));
    });
  }

  private async load(id: string): Promise<void> {
    this.state.set(this.store.entityMap()[id] ? 'ready' : 'loading');
    try {
      await this.store.loadOne(id);
      this.state.set('ready');
    } catch (error) {
      const notFound = error instanceof ApiError && (error.status === 404 || error.status === 400);
      this.state.set(notFound ? 'not-found' : 'error');
    }
  }
}
