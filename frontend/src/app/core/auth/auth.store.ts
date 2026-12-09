import { computed, inject } from '@angular/core';
import { signalStore, withComputed, withMethods, withProps } from '@ngrx/signals';
import { OidcSecurityService } from 'angular-auth-oidc-client';

export type Role = 'customer' | 'admin';

const KNOWN_ROLES: readonly Role[] = ['customer', 'admin'];
const RETURN_URL_KEY = 'novabank.returnUrl';
const DEFAULT_ROUTE = '/inicio';

export interface Session {
  username: string;
  name: string;
  /** Somente dígitos. Vazio se o usuário não tiver CPF cadastrado no Keycloak. */
  cpf: string;
  roles: Role[];
}

/**
 * Sessão do usuário, vinda do Keycloak (OIDC). Este store é uma fachada sobre a biblioteca
 * angular-auth-oidc-client: telas, guards e diretivas só conhecem isAuthenticated/hasRole/login/logout.
 * Trocar de biblioteca (ou de provedor de identidade) muda só este arquivo.
 *
 * ATENÇÃO: papéis no frontend servem para a EXPERIÊNCIA (esconder menu, redirecionar).
 * Quem garante a segurança é a API, que valida o token e o dono de cada conta.
 */
export const AuthStore = signalStore(
  { providedIn: 'root' },
  withProps(() => ({ _oidc: inject(OidcSecurityService) })),
  withComputed(({ _oidc }) => {
    const session = computed<Session | null>(() =>
      _oidc.authenticated().isAuthenticated ? toSession(_oidc.userData().userData) : null,
    );
    return {
      session,
      isAuthenticated: computed(() => session() !== null),
      isAdmin: computed(() => session()?.roles.includes('admin') ?? false),
      firstName: computed(() => session()?.name.split(' ')[0] ?? ''),
    };
  }),
  withMethods((store) => ({
    /** Vai para a página de login do Keycloak. Depois do login, volta para `returnUrl`. */
    login(returnUrl: string = DEFAULT_ROUTE): void {
      sessionStorage.setItem(RETURN_URL_KEY, safeInternalUrl(returnUrl));
      store._oidc.authorize();
    },

    /** Lê (e apaga) o destino guardado antes do login. */
    consumeReturnUrl(): string {
      const url = sessionStorage.getItem(RETURN_URL_KEY);
      sessionStorage.removeItem(RETURN_URL_KEY);
      return safeInternalUrl(url);
    },

    /**
     * Sai de verdade: revoga o refresh token no Keycloak e encerra a sessão SSO de lá
     * (senão o próximo "Entrar" logaria direto, sem pedir senha).
     */
    logout(): void {
      store._oidc.logoffAndRevokeTokens().subscribe();
    },

    /** Esquece os tokens só neste navegador (ex.: a API respondeu 401). */
    endLocalSession(): void {
      store._oidc.logoffLocal();
    },

    hasRole(roles: Role | Role[]): boolean {
      const mine = store.session()?.roles ?? [];
      return ([] as Role[]).concat(roles).some((role) => mine.includes(role));
    },
  })),
);

/** Converte as claims (dados externos, tipo `any`) em uma Session validada. */
function toSession(claims: unknown): Session | null {
  if (!claims || typeof claims !== 'object') return null;
  const c = claims as Record<string, unknown>;

  const roles = Array.isArray(c['roles'])
    ? c['roles'].filter((role): role is Role => KNOWN_ROLES.includes(role as Role))
    : [];
  const cpf = typeof c['cpf'] === 'string' && /^\d{11}$/.test(c['cpf']) ? c['cpf'] : '';
  const username = typeof c['preferred_username'] === 'string' ? c['preferred_username'] : '';
  const name = typeof c['name'] === 'string' && c['name'].trim() ? c['name'] : username;

  return { username, name, cpf, roles };
}

/** Só aceita caminho interno: evita "open redirect" (?returnUrl=https://site-malicioso). */
export function safeInternalUrl(url: string | null | undefined): string {
  return url?.startsWith('/') && !url.startsWith('//') && !url.startsWith('/\\')
    ? url
    : DEFAULT_ROUTE;
}
