import { provideRouter } from '@angular/router';
import { render, screen } from '@testing-library/angular';
import userEvent from '@testing-library/user-event';
import { of } from 'rxjs';
import { StatementApi } from '../../core/api/statement-api';
import type { Statement } from '../../core/api/statement.models';
import { anEntry } from '../../testing/fixtures';
import StatementPage from './statement.page';

const statement = (overrides: Partial<Statement> = {}): Statement => ({
  account: { id: 'acc', branch: '0001', number: '00000001-9', holderName: 'Ana Souza' },
  balance: 87.66,
  currency: 'BRL',
  items: [
    anEntry({
      id: 'e1',
      kind: 'transfer_out',
      direction: 'debit',
      description: 'Transferência enviada para conta 00000002-7',
      amount: 12.34,
      balanceAfter: 87.66,
    }),
  ],
  nextCursor: null,
  ...overrides,
});

async function setup(response = statement()) {
  const api = { get: vi.fn(() => of(response)) };
  await render(StatementPage, {
    inputs: { id: 'acc' },
    providers: [provideRouter([]), { provide: StatementApi, useValue: api }],
  });
  return { api, user: userEvent.setup() };
}

describe('StatementPage', () => {
  it('mostra conta, saldo e lançamentos com sinal de entrada/saída', async () => {
    await setup();

    expect(screen.getByText(/Conta 00000001-9 · Saldo R\$ 87,66/)).toBeTruthy();
    expect(await screen.findByText('Transferência enviada para conta 00000002-7')).toBeTruthy();
    expect(screen.getByRole('list', { name: 'Lançamentos' }).textContent).toContain('Saída:');
    expect(screen.getByText(/Fim do extrato · 1 lançamentos/)).toBeTruthy();
  });

  it('filtros refazem a busca desde o início', async () => {
    const { api, user } = await setup();

    await user.selectOptions(screen.getByLabelText('Tipo'), 'Só entradas');
    await user.selectOptions(screen.getByLabelText('Período'), 'Tudo');

    expect(api.get).toHaveBeenLastCalledWith('acc', { pageSize: 50, direction: 'credit' });
  });

  it('período sem lançamentos mostra estado vazio', async () => {
    await setup(statement({ items: [] }));
    expect(screen.getByText('Nenhum lançamento neste período.')).toBeTruthy();
  });
});
