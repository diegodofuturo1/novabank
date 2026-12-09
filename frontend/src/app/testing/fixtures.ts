import type { Account } from '../core/api/accounts.models';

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
