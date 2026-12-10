import { MatchersV3 } from '@pact-foundation/pact';
import { firstValueFrom } from 'rxjs';
import { TransfersApi } from '../transfers-api';
import { isoDateTime, pactWith, States, useMockServer } from './pact';

const { like, uuid, number, regex, fromProviderState } = MatchersV3;

const TRANSFER_ID = '0193a1b2-0000-7000-8000-0000000000f1';
const SOURCE_ID = '0193a1b2-0000-7000-8000-000000000001';
const DESTINATION_ID = '0193a1b2-0000-7000-8000-000000000002';
const IDEMPOTENCY_KEY = '6f1c2a9e-4b7d-4c1e-9a55-0d3b8f2e7c10';

/** Transferência recém-pedida: ainda não processada, então os campos do desfecho vêm null. */
const requested = {
  id: uuid(TRANSFER_ID),
  sourceAccountId: uuid(SOURCE_ID),
  destinationAccountId: uuid(DESTINATION_ID),
  amount: number(150),
  currency: like('BRL'),
  status: regex(/^(Requested|Completed|Rejected)$/, 'Requested'),
  requestedAt: isoDateTime('2026-12-09T10:00:00.1234567+00:00'),
  processedAt: null,
  rejectionCode: null,
  rejectionReason: null,
};

describe('Contrato novabank-web → transfers-api', () => {
  const pact = pactWith('transfers-api');
  const api = (url: string) => useMockServer(url, TransfersApi);

  it('pede uma transferência com chave de idempotência (202 Accepted)', () =>
    pact
      .addInteraction()
      .given(States.authenticated)
      .uponReceiving('o pedido de uma transferência')
      .withRequest('POST', '/api/v1/transfers', (request) =>
        request
          // A chave é obrigatória: sem ela a API responde 400. O formato (uuid) é o que o front gera.
          .headers({ 'Idempotency-Key': uuid(IDEMPOTENCY_KEY) })
          .jsonBody({
            sourceAccountId: SOURCE_ID,
            destinationAccountId: DESTINATION_ID,
            amount: 150,
          }),
      )
      .willRespondWith(202, (response) => response.jsonBody(requested))
      .executeTest(async (server) => {
        const transfer = await firstValueFrom(
          api(server.url).request(
            { sourceAccountId: SOURCE_ID, destinationAccountId: DESTINATION_ID, amount: 150 },
            IDEMPOTENCY_KEY,
          ),
        );
        expect(transfer.status).toBe('Requested');
      }));

  it('acompanha uma transferência pelo id', () =>
    pact
      .addInteraction()
      .given(States.hasTransfer)
      .uponReceiving('a consulta de uma transferência')
      .withRequest(
        'GET',
        fromProviderState('/api/v1/transfers/${transferId}', `/api/v1/transfers/${TRANSFER_ID}`),
      )
      .willRespondWith(200, (response) => response.jsonBody(requested))
      .executeTest(async (server) => {
        const transfer = await firstValueFrom(api(server.url).get(TRANSFER_ID));
        expect(transfer.id).toBe(TRANSFER_ID);
      }));
});
