import type { Account, Recipient } from '../core/api/accounts.models';
import type { AppNotification } from '../core/api/notifications.models';
import type { StatementEntry } from '../core/api/statement.models';
import type { Transfer } from '../core/api/transfers.models';

/** Fábrica de dados de teste: um objeto válido por padrão, e cada teste muda só o que importa. */
export const anAccount = (overrides: Partial<Account> = {}): Account => ({
  id: '0193a1b2-0000-7000-8000-000000000001',
  branch: '0001',
  number: '00000001-9',
  holderName: 'Ana Souza',
  holderCpf: '***.982.247-**',
  balance: 100,
  currency: 'BRL',
  status: 'Active',
  openedAt: '2026-12-08T10:00:00Z',
  ...overrides,
});

export const aNotification = (overrides: Partial<AppNotification> = {}): AppNotification => ({
  id: '0193a1b2-0000-7000-8000-0000000000a1',
  kind: 'transfer_completed',
  title: 'Transferência concluída',
  message: 'Sua transferência de R$ 12,34 foi concluída.',
  transferId: '0193a1b2-0000-7000-8000-0000000000f1',
  createdAt: '2026-12-09T12:00:00Z',
  readAt: null,
  ...overrides,
});

export const aTransfer = (overrides: Partial<Transfer> = {}): Transfer => ({
  id: '0193a1b2-0000-7000-8000-0000000000f1',
  sourceAccountId: '0193a1b2-0000-7000-8000-000000000001',
  destinationAccountId: '0193a1b2-0000-7000-8000-000000000002',
  amount: 12.34,
  currency: 'BRL',
  status: 'Requested',
  requestedAt: '2026-12-09T12:00:00Z',
  processedAt: null,
  rejectionCode: null,
  rejectionReason: null,
  ...overrides,
});

export const aRecipient = (overrides: Partial<Recipient> = {}): Recipient => ({
  id: '0193a1b2-0000-7000-8000-000000000002',
  branch: '0001',
  number: '00000002-7',
  holderName: 'Bruno L. S.',
  ...overrides,
});

export const anEntry = (overrides: Partial<StatementEntry> = {}): StatementEntry => ({
  id: '0193a1b2-0000-7000-8000-0000000000e1',
  postedAt: '2026-12-09T12:00:00Z',
  kind: 'deposit',
  direction: 'credit',
  description: 'Depósito',
  amount: 100,
  balanceAfter: 100,
  transferId: null,
  counterpartAccountNumber: null,
  ...overrides,
});
