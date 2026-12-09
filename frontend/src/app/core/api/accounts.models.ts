import type { components } from './accounts.schema';

// Apelidos legíveis para os tipos gerados do contrato OpenAPI (npm run api:generate).
// Se o backend mudar um campo, o tipo muda junto e o compilador aponta o que quebrou.
type Schemas = components['schemas'];

export type Account = Schemas['AccountResponse'];
export type AccountStatus = Schemas['AccountStatus'];
export type Balance = Schemas['BalanceResponse'];
export type OpenAccountRequest = Schemas['OpenAccountRequest'];
export type AmountRequest = Schemas['AmountRequest'];
/** totalPages é opcional no contrato porque é uma propriedade calculada no backend. */
export type AccountPage = Schemas['PagedResultOfAccountResponse'];

export interface ListAccountsQuery {
  cpf?: string;
  page?: number;
  pageSize?: number;
}

/** Destinatário de transferência: só id, agência, número e nome mascarado (é conta de outra pessoa). */
export type Recipient = Schemas['RecipientResponse'];
