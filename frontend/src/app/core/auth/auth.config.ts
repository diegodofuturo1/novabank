import { LogLevel, OpenIdConfiguration } from 'angular-auth-oidc-client';

/** Rota que recebe a volta do Keycloak com o ?code=... */
export const AUTH_CALLBACK_PATH = '/callback';

/**
 * OAuth2 Authorization Code Flow + PKCE (o fluxo recomendado para SPAs):
 * 1. authorize() gera um segredo aleatório (code_verifier), guarda na sessão e manda ao Keycloak só o
 *    hash dele (code_challenge).
 * 2. O usuário faz login NA PÁGINA DO KEYCLOAK (a SPA nunca vê a senha) e volta com um ?code=...
 * 3. A SPA troca o code + code_verifier pelos tokens. Quem interceptou só o code não tem o verifier.
 *
 * `authority` é o realm do Keycloak. Vem da configuração de execução (/config.json), não do build:
 * a mesma imagem serve qualquer ambiente (core/config/runtime-config.ts).
 */
export function buildAuthConfig(origin: string, authority: string): OpenIdConfiguration {
  return {
    authority,
    clientId: 'novabank-web',
    redirectUrl: origin + AUTH_CALLBACK_PATH,
    postLogoutRedirectUri: origin + '/login',
    scope: 'openid profile email',
    responseType: 'code',

    // Renovação silenciosa com refresh token (sem iframe, que cookies de terceiros bloqueiam).
    // O access token dura 5 min; 30 s antes de vencer a biblioteca troca por um novo.
    silentRenew: true,
    useRefreshToken: true,
    renewTimeBeforeTokenExpiresInSeconds: 30,
    // O Keycloak entrega refresh token sem o escopo offline_access (ele vale enquanto durar a sessão do SSO).
    // offline_access daria um token que sobrevive ao logout, o que um app de banco não quer: aviso silenciado.
    disableRefreshTokenOfflineAccessScopeWarning: true,
    ignoreNonceAfterRefresh: true,

    // Sem isto a biblioteca navega sozinha para "/" depois do login e o destino guardado se perde.
    // Com isto, quem decide é a nossa rota /callback (authCallbackRedirect).
    triggerAuthorizationResultEvent: true,

    // O token só é anexado às chamadas da NOSSA API: nunca vaza para outros domínios.
    secureRoutes: ['/api/'],

    // Busca nome, CPF e papéis no endpoint userinfo depois do login
    autoUserInfo: true,
    logLevel: LogLevel.Warn,
  };
}
