import { TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { AccountsApi } from '../../../core/api/accounts-api';
import { ApiError } from '../../../core/api/api-error';
import { TransfersApi } from '../../../core/api/transfers-api';
import type { Transfer } from '../../../core/api/transfers.models';
import { aRecipient, aTransfer, anAccount } from '../../../testing/fixtures';
import { AccountsStore } from '../../accounts/data/accounts.store';
import { TransferTracker, TrackingTimeoutError } from './transfer-tracker';
import { TransferWizardStore } from './transfer-wizard.store';

describe('TransferWizardStore', () => {
  const accountsApi = { findRecipient: vi.fn() };
  const transfersApi = { request: vi.fn() };
  const accounts = { entityMap: () => ({ [anAccount().id]: anAccount() }), loadOne: vi.fn() };
  let tracking: Subject<Transfer>;
  let store: InstanceType<typeof TransferWizardStore>;

  beforeEach(() => {
    vi.resetAllMocks();
    tracking = new Subject();
    TestBed.configureTestingModule({
      providers: [
        TransferWizardStore,
        { provide: AccountsApi, useValue: accountsApi },
        { provide: TransfersApi, useValue: transfersApi },
        { provide: AccountsStore, useValue: accounts },
        { provide: TransferTracker, useValue: { track: () => tracking.asObservable() } },
      ],
    });
    store = TestBed.inject(TransferWizardStore);
  });

  const reachReview = async (amount = 12.34) => {
    accountsApi.findRecipient.mockReturnValue(of(aRecipient()));
    await store.findRecipient('0001', '00000002-7');
    store.chooseAmount(anAccount().id, amount);
  };

  it('destinatário encontrado avança para o valor', async () => {
    accountsApi.findRecipient.mockReturnValue(of(aRecipient()));

    await store.findRecipient('0001', '00000002-7');

    expect(store.step()).toBe('amount');
    expect(store.recipient()?.holderName).toBe('Bruno L. S.');
  });

  it('destinatário inexistente mostra a mensagem do code e não avança', async () => {
    accountsApi.findRecipient.mockReturnValue(
      throwError(() => new ApiError(404, 'x', 'account.recipient_not_found')),
    );

    await store.findRecipient('0001', '99999999-0');

    expect(store.step()).toBe('recipient');
    expect(store.error()).toBe('Não encontramos uma conta ativa com essa agência e número.');
  });

  it('não deixa transferir para a própria conta de origem', async () => {
    accountsApi.findRecipient.mockReturnValue(of(aRecipient({ id: anAccount().id })));
    await store.findRecipient('0001', '00000001-9');

    store.chooseAmount(anAccount().id, 10);

    expect(store.step()).toBe('amount');
    expect(store.error()).toContain('diferente');
  });

  it('confirmar envia com Idempotency-Key e acompanha até o resultado', async () => {
    await reachReview();
    transfersApi.request.mockReturnValue(of(aTransfer()));

    await store.confirm();

    expect(transfersApi.request).toHaveBeenCalledWith(
      { sourceAccountId: anAccount().id, destinationAccountId: aRecipient().id, amount: 12.34 },
      expect.stringMatching(/^[0-9a-f-]{36}$/),
    );
    expect(store.step()).toBe('result');
    expect(store.tracking()).toBe('waiting');

    tracking.next(aTransfer({ status: 'Completed' }));

    expect(store.status()).toBe('Completed');
    expect(store.tracking()).toBe('done');
    expect(accounts.loadOne).toHaveBeenCalledWith(anAccount().id); // saldo atualizado
  });

  it('retentativa depois de falha de rede reusa a MESMA chave (não duplica)', async () => {
    await reachReview();
    transfersApi.request
      .mockReturnValueOnce(throwError(() => new ApiError(0, 'sem rede')))
      .mockReturnValueOnce(of(aTransfer()));

    await store.confirm();
    expect(store.step()).toBe('review');
    expect(store.error()).toContain('não será feita duas vezes');
    await store.confirm();

    const [first, second] = transfersApi.request.mock.calls.map(([, key]) => key);
    expect(second).toBe(first);
  });

  it('mudar o valor gera outra chave', async () => {
    await reachReview(10);
    const first = store.idempotencyKey();
    store.back();
    store.chooseAmount(anAccount().id, 20);
    expect(store.idempotencyKey()).not.toBe(first);
  });

  it('acompanhamento esgotado vira "timeout" (a transferência segue no servidor)', async () => {
    await reachReview();
    transfersApi.request.mockReturnValue(of(aTransfer()));
    await store.confirm();

    tracking.error(new TrackingTimeoutError());

    expect(store.tracking()).toBe('timeout');
    expect(store.status()).toBe('Requested');
  });
});
