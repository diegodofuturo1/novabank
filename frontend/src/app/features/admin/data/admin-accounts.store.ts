import { computed, inject } from '@angular/core';
import { tapResponse } from '@ngrx/operators';
import {
  patchState,
  signalStore,
  withComputed,
  withHooks,
  withMethods,
  withState,
} from '@ngrx/signals';
import { rxMethod } from '@ngrx/signals/rxjs-interop';
import { debounceTime, distinctUntilChanged, pipe, switchMap, tap } from 'rxjs';
import { AccountsApi } from '../../../core/api/accounts-api';
import type { AccountPage, ListAccountsQuery } from '../../../core/api/accounts.models';
import { ApiError } from '../../../core/api/api-error';

interface AdminAccountsState {
  cpf: string;
  page: number;
  pageSize: number;
  result: AccountPage | null;
  loading: boolean;
  error: string | null;
}

/**
 * Store do backoffice, SEM providedIn: 'root'. Ele é fornecido no componente (providers: [AdminAccountsStore]),
 * então nasce e morre com a tela: ao sair do backoffice, o estado é descartado.
 *
 * O fluxo é reativo: filtro e página são signals; withHooks liga esses signals ao rxMethod `load`,
 * que aplica debounce (espera o usuário parar de digitar) e switchMap (cancela a busca anterior).
 */
export const AdminAccountsStore = signalStore(
  withState<AdminAccountsState>({
    cpf: '',
    page: 1,
    pageSize: 10,
    result: null,
    loading: false,
    error: null,
  }),
  withComputed(({ result, page }) => ({
    items: computed(() => result()?.items ?? []),
    totalCount: computed(() => result()?.totalCount ?? 0),
    totalPages: computed(() => Math.max(1, result()?.totalPages ?? 1)),
    hasPrevious: computed(() => page() > 1),
    hasNext: computed(() => page() < (result()?.totalPages ?? 1)),
  })),
  withMethods((store, api = inject(AccountsApi)) => ({
    setCpf(cpf: string): void {
      patchState(store, { cpf, page: 1 });
    },
    goToPage(page: number): void {
      patchState(store, { page: Math.min(Math.max(1, page), store.totalPages()) });
    },
    load: rxMethod<ListAccountsQuery>(
      pipe(
        debounceTime(250),
        distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b)),
        tap(() => patchState(store, { loading: true, error: null })),
        switchMap((query) =>
          api.list(query).pipe(
            tapResponse({
              next: (result) => patchState(store, { result, loading: false }),
              error: (error: ApiError) =>
                patchState(store, { loading: false, error: error.message }),
            }),
          ),
        ),
      ),
    ),
  })),
  withHooks({
    onInit(store) {
      // CPF incompleto não filtra (evita buscar a cada dígito); vazio = todas as contas.
      store.load(
        computed(() => ({
          cpf: store.cpf().length === 11 ? store.cpf() : undefined,
          page: store.page(),
          pageSize: store.pageSize(),
        })),
      );
    },
  }),
);
