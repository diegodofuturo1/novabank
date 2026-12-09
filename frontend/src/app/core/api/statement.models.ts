import type { components } from './statement.schema';

type Schemas = components['schemas'];

export type Statement = Schemas['StatementResponse'];
export type StatementEntry = Schemas['StatementEntry'];

export type EntryDirection = 'credit' | 'debit';
export type EntryKind =
  'deposit' | 'withdrawal' | 'transfer_in' | 'transfer_out' | 'opening_balance';

export interface StatementQuery {
  /** ISO 8601. */
  from?: string;
  to?: string;
  direction?: EntryDirection;
  kind?: EntryKind;
  /** O nextCursor da página anterior (texto opaco: o cliente não interpreta). */
  cursor?: string;
  pageSize?: number;
}
