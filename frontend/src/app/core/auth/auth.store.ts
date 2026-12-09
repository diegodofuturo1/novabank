import { computed } from '@angular/core';
import {
  patchState,
  signalStore,
  withComputed,
  withHooks,
  withMethods,
  withState,
} from '@ngrx/signals';

export type Role = 'customer' | 'admin';

export interface Session {
  name: string;
  /** Somente dígitos. */
  cpf: string;
  role: Role;
}

interface AuthState {
  session: Session | null;
}

const STORAGE_KEY = 'novabank.session';

/**
 * Sessão do usuário (login SIMULADO).
 * Na Fase 3 a sessão passa a vir do Keycloak (OAuth2 + PKCE), mas a interface pública deste store
 * (isAuthenticated, hasRole, login/logout) continua a mesma: guards e telas não precisam mudar.
 *
 * SignalStore = estado (withState) + derivados (withComputed) + ações (withMethods) + ciclo de vida (withHooks).
 */
export const AuthStore = signalStore(
  { providedIn: 'root' },
  withState<AuthState>({ session: null }),
  withComputed(({ session }) => ({
    isAuthenticated: computed(() => session() !== null),
    isAdmin: computed(() => session()?.role === 'admin'),
    firstName: computed(() => session()?.name.split(' ')[0] ?? ''),
  })),
  withMethods((store) => ({
    login(session: Session): void {
      patchState(store, { session });
      sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    },
    logout(): void {
      patchState(store, { session: null });
      sessionStorage.removeItem(STORAGE_KEY);
    },
    hasRole(roles: Role | Role[]): boolean {
      const role = store.session()?.role;
      return role !== undefined && ([] as Role[]).concat(roles).includes(role);
    },
  })),
  withHooks({
    // Restaura a sessão ao recarregar a página (sessionStorage some ao fechar a aba)
    onInit(store) {
      const saved = readSession();
      if (saved) patchState(store, { session: saved });
    },
  }),
);

function readSession(): Session | null {
  try {
    const raw = sessionStorage.getItem(STORAGE_KEY);
    return raw ? (JSON.parse(raw) as Session) : null;
  } catch {
    return null;
  }
}
