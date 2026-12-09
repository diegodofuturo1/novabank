import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { AccountsApi } from '../../../core/api/accounts-api';
import { ApiError } from '../../../core/api/api-error';
import { anAccount } from '../../../testing/fixtures';
import { AccountsStore } from './accounts.store';

describe('AccountsStore', () => {
  // Dublê da API: o store é testado sem HTTP
  const api = {
    list: vi.fn(),
    get: vi.fn(),
    open: vi.fn(),
    deposit: vi.fn(),
    withdraw: vi.fn(),
  };

  let store: InstanceType<typeof AccountsStore>;

  beforeEach(() => {
    vi.resetAllMocks();
    TestBed.configureTestingModule({ providers: [{ provide: AccountsApi, useValue: api }] });
    store = TestBed.inject(AccountsStore);
  });

  it('carrega as contas do CPF e soma o saldo', () => {
    api.list.mockReturnValue(
      of({
        items: [anAccount({ balance: 0.1 }), anAccount({ id: 'b', balance: 0.2 })],
        page: 1,
        pageSize: 50,
        totalCount: 2,
      }),
    );

    store.loadByCpf('52998224725');

    expect(api.list).toHaveBeenCalledWith({ cpf: '52998224725', pageSize: 50 });
    expect(store.status()).toBe('loaded');
    expect(store.entities()).toHaveLength(2);
    expect(store.totalBalance()).toBe(0.3); // e não 0.30000000000000004
  });

  it('nunca busca sem CPF (evitaria listar todas as contas)', () => {
    store.loadByCpf('');
    expect(api.list).not.toHaveBeenCalled();
  });

  it('registra o erro de carregamento', () => {
    api.list.mockReturnValue(throwError(() => new ApiError(500, 'Falhou')));

    store.loadByCpf('52998224725');

    expect(store.status()).toBe('error');
    expect(store.error()).toBe('Falhou');
  });

  it('depósito atualiza só o saldo da conta', async () => {
    const account = anAccount();
    api.open.mockReturnValue(of(account));
    api.deposit.mockReturnValue(of({ accountId: account.id, balance: 150, currency: 'BRL' }));

    await store.open({ cpf: '52998224725', holderName: 'Ana Souza' });
    await store.deposit(account.id, 50);

    expect(store.entityMap()[account.id]).toMatchObject({ balance: 150, number: '00000001-9' });
  });

  it('saque com saldo insuficiente propaga o ApiError e não mexe no saldo', async () => {
    const account = anAccount();
    api.open.mockReturnValue(of(account));
    api.withdraw.mockReturnValue(
      throwError(() => new ApiError(422, 'Saldo insuficiente.', 'account.insufficient_funds')),
    );
    await store.open({ cpf: '52998224725', holderName: 'Ana Souza' });

    await expect(store.withdraw(account.id, 500)).rejects.toMatchObject({
      code: 'account.insufficient_funds',
    });
    expect(store.entityMap()[account.id].balance).toBe(100);
  });

  it('reset limpa tudo (logout)', async () => {
    api.open.mockReturnValue(of(anAccount()));
    await store.open({ cpf: '52998224725', holderName: 'Ana Souza' });

    store.reset();

    expect(store.entities()).toEqual([]);
    expect(store.status()).toBe('idle');
  });
});
