import { provideHttpClient, withFetch } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { MatchersV3, PactV4 } from '@pact-foundation/pact';
import { API_BASE_URL } from '../api-config';

/** Nome do consumidor em todos os contratos: o app web. */
export const CONSUMER = 'novabank-web';

export type Provider = 'accounts-api' | 'transfers-api' | 'statement-api' | 'notifications-api';

/**
 * Um contrato (pact) por API. Os arquivos vão para frontend/pacts/ e são versionados: é de lá que os testes
 * de cada API .NET leem o que o front espera (testes de contrato "consumer-driven").
 */
export function pactWith(provider: Provider): PactV4 {
  return new PactV4({ consumer: CONSUMER, provider, dir: 'pacts', logLevel: 'warn' });
}

/**
 * Prepara o TestBed para falar com o servidor falso do Pact. withFetch: usa o fetch do Node, que não aplica
 * CORS (o XHR do jsdom aplicaria, e o servidor do Pact está em outra porta).
 */
export function useMockServer<T>(url: string, api: new (...args: never[]) => T): T {
  TestBed.resetTestingModule();
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withFetch()),
      { provide: API_BASE_URL, useValue: `${url}/api/v1` },
    ],
  });
  return TestBed.inject(api);
}

/**
 * Data/hora ISO 8601 como o System.Text.Json escreve: a fração de segundo tem de 0 a 7 dígitos (zeros à
 * direita são cortados), então um formato fixo como "SSSSSS" falharia de vez em quando. Regex é o certo aqui.
 */
export function isoDateTime(example: string): MatchersV3.Matcher<string> {
  return MatchersV3.regex(
    /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,7})?(Z|[+-]\d{2}:\d{2})$/,
    example,
  );
}

/**
 * Estados do provider: o "given" de cada interação. A API .NET tem um handler para cada nome (os nomes são
 * parte do contrato). Os valores que só o servidor conhece (ids, CPF do usuário) voltam do handler e entram
 * na requisição via fromProviderState.
 */
export const States = {
  authenticated: 'o usuário está autenticado',
  noAccount: 'o usuário ainda não tem conta',
  hasAccount: 'o usuário tem uma conta',
  hasFunds: 'o usuário tem uma conta com saldo',
  otherAccount: 'existe a conta ativa de outro cliente',
  hasTransfer: 'o usuário pediu uma transferência',
  hasEntries: 'a conta do usuário tem lançamentos',
  hasNotifications: 'o usuário tem notificações',
  admin: 'o usuário é administrador',
} as const;
