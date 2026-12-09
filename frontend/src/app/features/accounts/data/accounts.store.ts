import { computed, inject } from '@angular/core';
import { tapResponse } from '@ngrx/operators';
import { patchState, signalStore, withComputed, withMethods, withState } from '@ngrx/signals';
import { setAllEntities, updateEntity, upsertEntity, withEntities } from '@ngrx/signals/entities';
import { rxMethod } from '@ngrx/signals/rxjs-interop';
import { filter, firstValueFrom, pipe, switchMap, tap } from 'rxjs';
import { AccountsApi } from '../../../core/api/accounts-api';
import type { Account, Balance, OpenAccountRequest } from '../../../core/api/accounts.models';
import { ApiError } from '../../../core/api/api-error';

type LoadStatus = 'idle' | 'loading' | 'loaded' | 'error';

interface AccountsState {
  status: LoadStatus;
  error: string | null;
}

/**
 * Estado das contas do cliente logado.
 *
 * - withEntities: guarda as contas normalizadas por id (entityMap + ids) e expõe entities().
 *   Atualizar o saldo de UMA conta não recria a lista toda.
 * - Leituras usam rxMethod (RxJS): switchMap cancela a requisição anterior se outra começar.
 * - Escritas são async/await: o componente precisa esperar o resultado para navegar ou mostrar erro.
 */
export const AccountsStore = signalStore(
  { providedIn: 'root' },
  withEntities<Account>(),
  withState<AccountsState>({ status: 'idle', error: null }),
  withComputed(({ entities, status }) => ({
    // Arredonda para centavos: somar números de ponto flutuante acumula erro (0.1 + 0.2 = 0.30000000000000004)
    totalBalance: computed(
      () => Math.round(entities().reduce((sum, account) => sum + account.balance, 0) * 100) / 100,
    ),
    hasAccounts: computed(() => entities().length > 0),
    isLoading: computed(() => status() === 'loading'),
  })),
  withMethods((store, api = inject(AccountsApi)) => {
    const applyBalance = (balance: Balance): void =>
      patchState(
        store,
        updateEntity({ id: balance.accountId, changes: { balance: balance.balance } }),
      );

    return {
      /**
       * Carrega as contas de um CPF. Aceita valor fixo, signal ou observable.
       * O filter é uma trava de segurança: sem CPF a API listaria TODAS as contas
       * (ex.: o signal da sessão vira vazio durante o logout).
       */
      loadByCpf: rxMethod<string>(
        pipe(
          filter((cpf) => cpf.length === 11),
          tap(() => patchState(store, { status: 'loading', error: null })),
          switchMap((cpf) =>
            api.list({ cpf, pageSize: 50 }).pipe(
              tapResponse({
                next: (page) => patchState(store, setAllEntities(page.items), { status: 'loaded' }),
                error: (error: ApiError) =>
                  patchState(store, { status: 'error', error: error.message }),
              }),
            ),
          ),
        ),
      ),

      /** Garante a conta no store (ex.: acesso direto pela URL /contas/:id). */
      async loadOne(id: string): Promise<Account> {
        const account = await firstValueFrom(api.get(id));
        patchState(store, upsertEntity(account));
        return account;
      },

      async open(request: OpenAccountRequest): Promise<Account> {
        const account = await firstValueFrom(api.open(request));
        patchState(store, upsertEntity(account));
        return account;
      },

      async deposit(id: string, amount: number): Promise<Balance> {
        const balance = await firstValueFrom(api.deposit(id, amount));
        applyBalance(balance);
        return balance;
      },

      async withdraw(id: string, amount: number): Promise<Balance> {
        const balance = await firstValueFrom(api.withdraw(id, amount));
        applyBalance(balance);
        return balance;
      },

      /** Ao sair, nada do usuário anterior pode ficar em memória. */
      reset(): void {
        patchState(store, setAllEntities([] as Account[]), { status: 'idle', error: null });
      },
    };
  }),
);
