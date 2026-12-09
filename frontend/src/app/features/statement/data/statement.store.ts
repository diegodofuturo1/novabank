import { computed, inject } from '@angular/core';
import { tapResponse } from '@ngrx/operators';
import { patchState, signalStore, withComputed, withMethods, withState } from '@ngrx/signals';
import { rxMethod } from '@ngrx/signals/rxjs-interop';
import { exhaustMap, filter, pipe, switchMap, tap } from 'rxjs';
import { ApiError } from '../../../core/api/api-error';
import { StatementApi } from '../../../core/api/statement-api';
import type {
  EntryDirection,
  Statement,
  StatementEntry,
  StatementQuery,
} from '../../../core/api/statement.models';

export const PAGE_SIZE = 50;

export type Period = '7' | '30' | '90' | 'all';

export interface StatementFilters {
  period: Period;
  direction: EntryDirection | '';
}

interface StatementState {
  accountId: string | null;
  filters: StatementFilters;
  account: Statement['account'] | null;
  balance: number;
  items: StatementEntry[];
  nextCursor: string | null;
  status: 'idle' | 'loading' | 'loaded' | 'error' | 'not-found';
  loadingMore: boolean;
}

/** Converte os filtros da tela na query da API (período vira a data "from"). */
export function toQuery(filters: StatementFilters, now = new Date()): StatementQuery {
  const query: StatementQuery = { pageSize: PAGE_SIZE };
  if (filters.period !== 'all') {
    const from = new Date(now);
    from.setDate(from.getDate() - Number(filters.period));
    query.from = from.toISOString();
  }
  if (filters.direction) query.direction = filters.direction;
  return query;
}

/**
 * Extrato de uma conta, lido da Statement API (read model no MongoDB).
 *
 * Paginação por CURSOR (keyset), não por número de página: a API devolve `nextCursor` = "continue depois
 * deste item". Lançamentos novos entrando no topo não fazem itens se repetirem ou sumirem entre as páginas,
 * o que aconteceria com page=2 (OFFSET). Combina com scroll infinito: só existe "a próxima", nunca "a página 7".
 */
export const StatementStore = signalStore(
  withState<StatementState>({
    accountId: null,
    filters: { period: '30', direction: '' },
    account: null,
    balance: 0,
    items: [],
    nextCursor: null,
    status: 'idle',
    loadingMore: false,
  }),
  withComputed(({ nextCursor, items, status }) => ({
    hasMore: computed(() => nextCursor() !== null),
    isEmpty: computed(() => status() === 'loaded' && items().length === 0),
  })),
  withMethods((store, api = inject(StatementApi)) => {
    /** Primeira página. switchMap: trocar o filtro no meio de uma busca cancela a anterior. */
    const reload = rxMethod<void>(
      pipe(
        filter(() => store.accountId() !== null),
        tap(() => patchState(store, { status: 'loading', items: [], nextCursor: null })),
        switchMap(() =>
          api.get(store.accountId()!, toQuery(store.filters())).pipe(
            tapResponse({
              next: (statement) =>
                patchState(store, {
                  account: statement.account,
                  balance: statement.balance,
                  items: statement.items,
                  nextCursor: statement.nextCursor,
                  status: 'loaded',
                }),
              error: (error: ApiError) =>
                patchState(store, { status: error.status === 404 ? 'not-found' : 'error' }),
            }),
          ),
        ),
      ),
    );

    return {
      load(accountId: string): void {
        patchState(store, { accountId });
        reload();
      },

      setFilters(filters: StatementFilters): void {
        patchState(store, { filters });
        reload();
      },

      /**
       * Próxima página (scroll chegou perto do fim). exhaustMap: enquanto uma busca está em andamento,
       * novos pedidos são IGNORADOS. O evento de scroll dispara muitas vezes; sem isso, a mesma página viria repetida.
       */
      loadMore: rxMethod<void>(
        pipe(
          filter(() => store.status() === 'loaded' && store.nextCursor() !== null),
          exhaustMap(() => {
            patchState(store, { loadingMore: true });
            return api
              .get(store.accountId()!, {
                ...toQuery(store.filters()),
                cursor: store.nextCursor()!,
              })
              .pipe(
                tapResponse({
                  next: (page) =>
                    patchState(store, {
                      items: [...store.items(), ...page.items],
                      nextCursor: page.nextCursor,
                    }),
                  error: () => undefined, // o próximo scroll tenta de novo
                  finalize: () => patchState(store, { loadingMore: false }),
                }),
              );
          }),
        ),
      ),
    };
  }),
);
