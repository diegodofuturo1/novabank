import { provideRouter } from '@angular/router';
import { render, screen } from '@testing-library/angular';
import userEvent from '@testing-library/user-event';
import { Subject, of } from 'rxjs';
import { AccountsApi } from '../../core/api/accounts-api';
import { TransfersApi } from '../../core/api/transfers-api';
import type { Transfer } from '../../core/api/transfers.models';
import { FakeOidc, provideFakeOidc } from '../../testing/fake-oidc';
import { aRecipient, aTransfer, anAccount } from '../../testing/fixtures';
import { TransferTracker } from './data/transfer-tracker';
import TransferPage from './transfer.page';

async function setup() {
  const oidc = new FakeOidc();
  oidc.signIn();
  const tracking = new Subject<Transfer>();
  const accountsApi = {
    list: vi.fn(() =>
      of({ items: [anAccount({ balance: 100 })], page: 1, pageSize: 50, totalCount: 1 }),
    ),
    get: vi.fn(() => of(anAccount({ balance: 87.66 }))),
    findRecipient: vi.fn(() => of(aRecipient())),
  };
  const transfersApi = { request: vi.fn(() => of(aTransfer())) };

  await render(TransferPage, {
    providers: [
      provideRouter([]),
      provideFakeOidc(oidc),
      { provide: AccountsApi, useValue: accountsApi },
      { provide: TransfersApi, useValue: transfersApi },
      { provide: TransferTracker, useValue: { track: () => tracking.asObservable() } },
    ],
  });
  return { user: userEvent.setup(), tracking, transfersApi };
}

describe('TransferPage (assistente)', () => {
  it('percorre os passos e mostra o resultado em tempo real', async () => {
    const { user, tracking, transfersApi } = await setup();

    await user.type(screen.getByLabelText('Conta'), '00000002-7');
    await user.click(screen.getByRole('button', { name: 'Continuar' }));

    expect(await screen.findByText('Bruno L. S.')).toBeTruthy();
    await user.type(screen.getByLabelText('Valor (R$)'), '1234');
    await user.click(screen.getByRole('button', { name: 'Revisar' }));

    expect(await screen.findByRole('heading', { name: 'Confira antes de confirmar' })).toBeTruthy();
    expect(screen.getByText('R$ 12,34')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'Confirmar transferência' }));

    expect(transfersApi.request).toHaveBeenCalledTimes(1);
    expect(await screen.findByRole('heading', { name: 'Processando…' })).toBeTruthy();

    tracking.next(aTransfer({ status: 'Completed' }));

    expect(await screen.findByRole('heading', { name: 'Transferência concluída' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Ver extrato' }).getAttribute('href')).toBe(
      `/contas/${anAccount().id}/extrato`,
    );
  });

  it('avisa saldo insuficiente antes de ir ao servidor', async () => {
    const { user, transfersApi } = await setup();
    await user.type(screen.getByLabelText('Conta'), '000000027');
    await user.click(screen.getByRole('button', { name: 'Continuar' }));
    await screen.findByText('Bruno L. S.');

    await user.type(screen.getByLabelText('Valor (R$)'), '50000');
    await user.click(screen.getByRole('button', { name: 'Revisar' }));

    expect(screen.getByText('Saldo insuficiente. Disponível: R$ 100,00.')).toBeTruthy();
    expect(transfersApi.request).not.toHaveBeenCalled();
  });

  it('recusa mostra o motivo vindo do antifraude', async () => {
    const { user, tracking } = await setup();
    await user.type(screen.getByLabelText('Conta'), '00000002-7');
    await user.click(screen.getByRole('button', { name: 'Continuar' }));
    await screen.findByText('Bruno L. S.');
    await user.type(screen.getByLabelText('Valor (R$)'), '1000');
    await user.click(screen.getByRole('button', { name: 'Revisar' }));
    await user.click(await screen.findByRole('button', { name: 'Confirmar transferência' }));

    tracking.next(
      aTransfer({
        status: 'Rejected',
        rejectionReason: 'Valor acima do limite por transferência.',
      }),
    );

    expect(await screen.findByRole('heading', { name: 'Transferência recusada' })).toBeTruthy();
    expect(screen.getByText('Valor acima do limite por transferência.')).toBeTruthy();
  });
});
