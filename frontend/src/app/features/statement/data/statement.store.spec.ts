import { TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { ApiError } from '../../../core/api/api-error';
import { StatementApi } from '../../../core/api/statement-api';
import type { Statement } from '../../../core/api/statement.models';
import { anEntry } from '../../../testing/fixtures';
import { PAGE_SIZE, StatementStore, toQuery } from './statement.store';

const page = (ids: string[], nextCursor: string | null = null): Statement => ({
  account: { id: 'acc', branch: '0001', number: '00000001-9', holderName: 'Ana Souza' },
  balance: 100,
  currency: 'BRL',
  items: ids.map((id) => anEntry({ id })),
  nextCursor,
});

describe('StatementStore', () => {
  const api = { get: vi.fn() };
  let store: InstanceType<typeof StatementStore>;

  beforeEach(() => {
    vi.resetAllMocks();
    TestBed.configureTestingModule({
      providers: [StatementStore, { provide: StatementApi, useValue: api }],
    });
    store = TestBed.inject(StatementStore);
  });

  it('toQuery: período vira "from" e direção vazia não é enviada', () => {
    const now = new Date('2026-12-09T12:00:00Z');
    expect(toQuery({ period: '7', direction: '' }, now)).toEqual({
      pageSize: PAGE_SIZE,
      from: '2026-12-02T12:00:00.000Z',
    });
    expect(toQuery({ period: 'all', direction: 'debit' }, now)).toEqual({
      pageSize: PAGE_SIZE,
      direction: 'debit',
    });
  });

  it('carrega a primeira página', () => {
    api.get.mockReturnValue(of(page(['a', 'b'], 'cursor-1')));

    store.load('acc');

    expect(api.get).toHaveBeenCalledWith('acc', expect.objectContaining({ pageSize: PAGE_SIZE }));
    expect(store.items().map((e) => e.id)).toEqual(['a', 'b']);
    expect(store.hasMore()).toBe(true);
    expect(store.account()?.number).toBe('00000001-9');
  });

  it('loadMore anexa a próxima página usando o cursor', () => {
    api.get
      .mockReturnValueOnce(of(page(['a', 'b'], 'cursor-1')))
      .mockReturnValueOnce(of(page(['c'], null)));
    store.load('acc');

    store.loadMore();

    expect(api.get).toHaveBeenLastCalledWith(
      'acc',
      expect.objectContaining({ cursor: 'cursor-1' }),
    );
    expect(store.items().map((e) => e.id)).toEqual(['a', 'b', 'c']);
    expect(store.hasMore()).toBe(false);
  });

  it('loadMore ignora chamadas repetidas enquanto uma busca está em andamento', () => {
    const pending = new Subject<Statement>();
    api.get.mockReturnValueOnce(of(page(['a'], 'cursor-1'))).mockReturnValueOnce(pending);
    store.load('acc');

    store.loadMore();
    store.loadMore();
    store.loadMore();

    expect(api.get).toHaveBeenCalledTimes(2);
    expect(store.loadingMore()).toBe(true);
    pending.next(page(['b']));
    pending.complete();
    expect(store.loadingMore()).toBe(false);
  });

  it('trocar o filtro recomeça do início', () => {
    api.get.mockReturnValue(of(page(['a'], 'cursor-1')));
    store.load('acc');

    store.setFilters({ period: 'all', direction: 'credit' });

    expect(api.get).toHaveBeenLastCalledWith('acc', { pageSize: PAGE_SIZE, direction: 'credit' });
  });

  it('conta que não existe (ou de outra pessoa) vira not-found', () => {
    api.get.mockReturnValue(throwError(() => new ApiError(404, 'Conta não encontrada')));
    store.load('acc');
    expect(store.status()).toBe('not-found');
  });
});
