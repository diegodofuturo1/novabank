import { Provider, signal } from '@angular/core';
import { AuthenticatedResult, OidcSecurityService, UserDataResult } from 'angular-auth-oidc-client';
import { of } from 'rxjs';

export interface FakeUser {
  username?: string;
  name?: string;
  cpf?: string;
  roles?: string[];
}

const signedOut = (): AuthenticatedResult => ({
  isAuthenticated: false,
  allConfigsAuthenticated: [],
});

/**
 * Dublê do OidcSecurityService: expõe os mesmos signals (authenticated, userData) que a biblioteca,
 * sem Keycloak nem redirecionamento. O AuthStore REAL roda em cima dele nos testes.
 */
export class FakeOidc {
  readonly authenticated = signal<AuthenticatedResult>(signedOut());
  readonly userData = signal<UserDataResult>({ userData: null, allUserData: [] });

  readonly authorize = vi.fn();
  readonly logoffLocal = vi.fn(() => this.signOut());
  readonly logoffAndRevokeTokens = vi.fn(() => {
    this.signOut();
    return of(null);
  });

  /** Simula a volta do Keycloak com o usuário logado (claims como as do realm novabank). */
  signIn(user: FakeUser = {}): void {
    this.userData.set({
      userData: {
        preferred_username: user.username ?? 'ana',
        name: user.name ?? 'Ana Souza',
        cpf: user.cpf ?? '52998224725',
        roles: user.roles ?? ['customer'],
      },
      allUserData: [],
    });
    this.authenticated.set({ isAuthenticated: true, allConfigsAuthenticated: [] });
  }

  signOut(): void {
    this.authenticated.set(signedOut());
    this.userData.set({ userData: null, allUserData: [] });
  }
}

export function provideFakeOidc(fake: FakeOidc): Provider[] {
  return [{ provide: OidcSecurityService, useValue: fake }];
}
