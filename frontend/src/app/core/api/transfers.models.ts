import type { components } from './transfers.schema';

type Schemas = components['schemas'];

export type Transfer = Schemas['TransferResponse'];
export type TransferStatus = Schemas['TransferStatus'];
export type TransferRequest = Schemas['TransferRequest'];
