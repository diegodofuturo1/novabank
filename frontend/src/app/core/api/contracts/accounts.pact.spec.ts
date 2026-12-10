import { HttpErrorResponse } from '@angular/common/http';
import { MatchersV3 } from '@pact-foundation/pact';
import { firstValueFrom } from 'rxjs';
import { AccountsApi } from '../accounts-api';
import { ApiError } from '../api-error';
import { isoDateTime, pactWith, States, useMockServer } from './pact';

const { like, uuid, number, integer, regex, eachLike, fromProviderState } = MatchersV3;

// Valores de EXEMPLO: o front testa com eles; na verificação, a API troca pelos que o estado criou.
const ACCOUNT_ID = '0193a1b2-0000-7000-8000-000000000001';
const CPF = '52998224725';

/** O que o front espera de uma conta (os matchers dizem o TIPO/FORMATO; o valor é só exemplo). */
const account = {
  id: uuid(ACCOUNT_ID),
  branch: regex(/^\d{4}$/, '0001'),
  number: regex(/^\d{8}-\d$/, '00000001-9'),
  holderName: like('Ana Souza'),
  holderCpf: regex(/^\*\*\*\.\d{3}\.\d{3}-\*\*$/, '***.982.247-**'),
  balance: number(100.5),
  currency: like('BRL'),
  status: regex(/^(Active|Blocked|Closed)$/, 'Active'),
  openedAt: isoDateTime('2026-12-09T10:00:00.123456+00:00'),
};

const balance = { accountId: uuid(ACCOUNT_ID), balance: number(150.5), currency: like('BRL') };

/** Caminho com o id que o estado criou (no front, o exemplo). */
const accountPath = (suffix = '') =>
  fromProviderState(
    `/api/v1/accounts/\${accountId}${suffix}`,
    `/api/v1/accounts/${ACCOUNT_ID}${suffix}`,
  );

describe('Contrato novabank-web → accounts-api', () => {
  const pact = pactWith('accounts-api');
  const api = (url: string) => useMockServer(url, AccountsApi);

  it('abre a conta do próprio usuário', () =>
    pact
      .addInteraction()
      .given(States.noAccount)
      .uponReceiving('a abertura de uma conta')
      .withRequest('POST', '/api/v1/accounts', (request) =>
        request.jsonBody({ cpf: fromProviderState('${cpf}', CPF), holderName: like('Ana Souza') }),
      )
      .willRespondWith(201, (response) => response.jsonBody({ ...account, balance: number(0) }))
      .executeTest(async (server) => {
        const opened = await firstValueFrom(
          api(server.url).open({ cpf: CPF, holderName: 'Ana Souza' }),
        );
        expect(opened.id).toBe(ACCOUNT_ID);
      }));

  it('consulta uma conta', () =>
    pact
      .addInteraction()
      .given(States.hasAccount)
      .uponReceiving('a consulta de uma conta')
      .withRequest('GET', accountPath())
      .willRespondWith(200, (response) => response.jsonBody(account))
      .executeTest(async (server) => {
        const found = await firstValueFrom(api(server.url).get(ACCOUNT_ID));
        expect(found.balance).toBe(100.5);
      }));

  it('lista as contas do usuário', () =>
    pact
      .addInteraction()
      .given(States.hasAccount)
      .uponReceiving('a listagem das contas de um CPF')
      .withRequest('GET', '/api/v1/accounts', (request) =>
        request.query({ cpf: fromProviderState('${cpf}', CPF), pageSize: '50' }),
      )
      .willRespondWith(200, (response) =>
        response.jsonBody({
          items: eachLike(account),
          page: integer(1),
          pageSize: integer(50),
          totalCount: integer(1),
        }),
      )
      .executeTest(async (server) => {
        const page = await firstValueFrom(api(server.url).list({ cpf: CPF, pageSize: 50 }));
        expect(page.items[0].id).toBe(ACCOUNT_ID);
      }));

  it('deposita na conta', () =>
    pact
      .addInteraction()
      .given(States.hasAccount)
      .uponReceiving('um depósito')
      .withRequest('POST', accountPath('/deposits'), (request) =>
        request.jsonBody({ amount: 150.5 }),
      )
      .willRespondWith(200, (response) => response.jsonBody(balance))
      .executeTest(async (server) => {
        const result = await firstValueFrom(api(server.url).deposit(ACCOUNT_ID, 150.5));
        expect(result.balance).toBe(150.5);
      }));

  it('saca da conta com saldo', () =>
    pact
      .addInteraction()
      .given(States.hasFunds)
      .uponReceiving('um saque')
      .withRequest('POST', accountPath('/withdrawals'), (request) =>
        request.jsonBody({ amount: 50 }),
      )
      .willRespondWith(200, (response) => response.jsonBody(balance))
      .executeTest(async (server) => {
        const result = await firstValueFrom(api(server.url).withdraw(ACCOUNT_ID, 50));
        expect(result.accountId).toBe(ACCOUNT_ID);
      }));

  it('encontra o destinatário de uma transferência', () =>
    pact
      .addInteraction()
      .given(States.otherAccount)
      .uponReceiving('a busca de um destinatário existente')
      .withRequest('GET', '/api/v1/accounts/recipient', (request) =>
        request.query({
          branch: fromProviderState('${branch}', '0001'),
          number: fromProviderState('${number}', '00000002-7'),
        }),
      )
      .willRespondWith(200, (response) =>
        response.jsonBody({
          id: uuid(ACCOUNT_ID),
          branch: regex(/^\d{4}$/, '0001'),
          number: regex(/^\d{8}-\d$/, '00000002-7'),
          // Nome de terceiro chega mascarado ("Bruno L. S."): o contrato fixa só que é texto
          holderName: like('Bruno L. S.'),
        }),
      )
      .executeTest(async (server) => {
        const recipient = await firstValueFrom(api(server.url).findRecipient('0001', '00000002-7'));
        expect(recipient.holderName).toBe('Bruno L. S.');
      }));

  it('recebe 404 com code estável quando o destinatário não existe', () =>
    pact
      .addInteraction()
      .given(States.authenticated)
      .uponReceiving('a busca de um destinatário inexistente')
      .withRequest('GET', '/api/v1/accounts/recipient', (request) =>
        request.query({ branch: '0001', number: '99999999-0' }),
      )
      .willRespondWith(404, (response) =>
        response
          .headers({
            'Content-Type': regex(/^application\/problem\+json/, 'application/problem+json'),
          })
          // O front decide a mensagem pelo code: ele é contrato, então vai com valor EXATO (sem matcher)
          .jsonBody({
            status: 404,
            code: 'account.recipient_not_found',
            detail: like('Nenhuma conta ativa.'),
          }),
      )
      .executeTest(async (server) => {
        const error = await firstValueFrom(
          api(server.url).findRecipient('0001', '99999999-0'),
        ).catch((e: unknown) => e);
        // Passa pelo mesmo tradutor que o interceptor usa: prova que o front entende o corpo de erro
        const apiError = ApiError.from(error as HttpErrorResponse);
        expect(apiError.status).toBe(404);
        expect(apiError.code).toBe('account.recipient_not_found');
      }));
});
