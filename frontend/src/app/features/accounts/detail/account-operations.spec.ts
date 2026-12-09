import { render, screen } from '@testing-library/angular';
import userEvent from '@testing-library/user-event';
import { ApiError } from '../../../core/api/api-error';
import { AccountsStore } from '../data/accounts.store';
import { anAccount } from '../../../testing/fixtures';
import { AccountOperations } from './account-operations';

async function setup() {
  const store = { deposit: vi.fn(), withdraw: vi.fn() };
  await render(AccountOperations, {
    inputs: { account: anAccount({ balance: 100 }) },
    providers: [{ provide: AccountsStore, useValue: store }],
  });
  return { store, user: userEvent.setup() };
}

describe('AccountOperations', () => {
  it('deposita o valor digitado em centavos', async () => {
    const { store, user } = await setup();
    store.deposit.mockResolvedValue({ accountId: 'x', balance: 112.5, currency: 'BRL' });

    await user.type(screen.getByLabelText('Valor (R$)'), '1250');
    await user.click(screen.getByRole('button', { name: 'Confirmar depósito' }));

    expect(store.deposit).toHaveBeenCalledWith(anAccount().id, 12.5);
  });

  it('não envia valor vazio', async () => {
    const { store, user } = await setup();

    await user.click(screen.getByRole('button', { name: 'Confirmar depósito' }));

    expect(store.deposit).not.toHaveBeenCalled();
    expect(screen.getByText('Campo obrigatório.')).toBeTruthy();
  });

  it('traduz o code do backend em mensagem (saldo insuficiente)', async () => {
    const { store, user } = await setup();
    store.withdraw.mockRejectedValue(
      new ApiError(422, 'Saldo insuficiente.', 'account.insufficient_funds'),
    );

    await user.click(screen.getByLabelText('Sacar'));
    await user.type(screen.getByLabelText('Valor (R$)'), '50000');
    await user.click(screen.getByRole('button', { name: 'Confirmar saque' }));

    expect(await screen.findByRole('alert')).toHaveProperty(
      'textContent',
      'Saldo insuficiente para este saque.',
    );
  });

  it('conta bloqueada não mostra o formulário', async () => {
    await render(AccountOperations, {
      inputs: { account: anAccount({ status: 'Blocked' }) },
      providers: [{ provide: AccountsStore, useValue: {} }],
    });

    expect(screen.queryByRole('button')).toBeNull();
    expect(screen.getByText('Esta conta não aceita movimentações.')).toBeTruthy();
  });
});
