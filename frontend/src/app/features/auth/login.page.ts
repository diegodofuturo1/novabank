import { Component, booleanAttribute, inject, input, isDevMode } from '@angular/core';
import { AuthStore } from '../../core/auth/auth.store';

/**
 * Porta de entrada. A SPA não tem formulário de senha: o botão leva à página de login do Keycloak
 * (OAuth2 Authorization Code + PKCE). A senha nunca passa pelo código do NovaBank Web.
 */
@Component({
  selector: 'app-login-page',
  templateUrl: './login.page.html',
  styleUrl: './login.page.scss',
})
export default class LoginPage {
  private readonly auth = inject(AuthStore);

  /** Vem da query string (?returnUrl=/contas/nova) graças a withComponentInputBinding(). */
  readonly returnUrl = input<string>();

  /** ?falha=1: a volta do Keycloak não completou o login (code expirado, state inválido...). */
  readonly falha = input(false, { transform: booleanAttribute });

  /** Em desenvolvimento, mostra os usuários de teste do realm (infra/k8s/helm/novabank/files/keycloak). */
  protected readonly devMode = isDevMode();

  protected signIn(): void {
    this.auth.login(this.returnUrl());
  }
}
