import { MatchersV3 } from '@pact-foundation/pact';
import { firstValueFrom } from 'rxjs';
import { StatementApi } from '../statement-api';
import { isoDateTime, pactWith, States, useMockServer } from './pact';

const { like, uuid, number, regex, eachLike, fromProviderState } = MatchersV3;

const ACCOUNT_ID = '0193a1b2-0000-7000-8000-000000000001';
const UNKNOWN_ACCOUNT_ID = '0193a1b2-0000-7000-8000-0000000000ff';

describe('Contrato novabank-web → statement-api', () => {
  const pact = pactWith('statement-api');
  const api = (url: string) => useMockServer(url, StatementApi);

  it('lê a primeira página do extrato', () =>
    pact
      .addInteraction()
      .given(States.hasEntries)
      .uponReceiving('a consulta do extrato de uma conta')
      .withRequest(
        'GET',
        fromProviderState('/api/v1/statements/${accountId}', `/api/v1/statements/${ACCOUNT_ID}`),
        (request) => request.query({ pageSize: '50' }),
      )
      .willRespondWith(200, (response) =>
        response.jsonBody({
          account: {
            id: uuid(ACCOUNT_ID),
            branch: regex(/^\d{4}$/, '0001'),
            number: regex(/^\d{8}-\d$/, '00000001-9'),
            holderName: like('Ana Souza'),
          },
          balance: number(100),
          currency: like('BRL'),
          items: eachLike({
            id: like('0193a1b2-0000-7000-8000-00000000e001'),
            postedAt: isoDateTime('2026-12-09T10:00:00+00:00'),
            kind: regex(
              /^(deposit|withdrawal|transfer_in|transfer_out|opening_balance)$/,
              'deposit',
            ),
            direction: regex(/^(credit|debit)$/, 'credit'),
            description: like('Depósito'),
            amount: number(100),
            balanceAfter: number(100),
            // Depósito não tem transferência nem contraparte: null faz parte do contrato
            transferId: null,
            counterpartAccountNumber: null,
          }),
          // Página única: sem próxima página o cursor vem null (o front para de pedir)
          nextCursor: null,
        }),
      )
      .executeTest(async (server) => {
        const statement = await firstValueFrom(api(server.url).get(ACCOUNT_ID, { pageSize: 50 }));
        expect(statement.items[0].kind).toBe('deposit');
        expect(statement.nextCursor).toBeNull();
      }));

  it('recebe 404 para conta que não existe ou não é do usuário', () =>
    pact
      .addInteraction()
      .given(States.authenticated)
      .uponReceiving('a consulta do extrato de uma conta desconhecida')
      .withRequest('GET', `/api/v1/statements/${UNKNOWN_ACCOUNT_ID}`, (request) =>
        request.query({ pageSize: '50' }),
      )
      .willRespondWith(404)
      .executeTest(async (server) => {
        const error = await firstValueFrom(
          api(server.url).get(UNKNOWN_ACCOUNT_ID, { pageSize: 50 }),
        ).catch((e: unknown) => e);
        // O store mostra "conta não encontrada" olhando só o status
        expect(error).toMatchObject({ status: 404 });
      }));
});
