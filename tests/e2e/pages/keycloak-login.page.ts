import { expect, type Page } from '@playwright/test';
import type { User } from '../support/users';

/**
 * A tela de login é do KEYCLOAK, não do Angular: a SPA nunca vê a senha (Authorization Code + PKCE).
 * O E2E faz o mesmo caminho do usuário: clica em "Entrar", digita a senha no Keycloak e volta com o código.
 * Os ids (#username, #password, #kc-login) são estáveis no tema padrão e não mudam com o idioma.
 */
export class KeycloakLoginPage {
  constructor(private readonly page: Page) {}

  async signIn(user: User): Promise<void> {
    await this.page.goto('/login');
    await this.page.getByRole('button', { name: 'Entrar' }).click();

    await expect(this.page).toHaveURL(/\/realms\/novabank\/protocol\/openid-connect\/auth/);
    await this.page.locator('#username').fill(user.username);
    await this.page.locator('#password').fill(user.password);
    await this.page.locator('#kc-login').click();

    await expect(this.page).toHaveURL(/\/inicio$/);
  }

  /**
   * Com a sessão do Keycloak já aberta (cookies do auth.setup.ts), "Entrar" volta direto, sem pedir senha:
   * é o SSO. A SPA só precisa refazer a troca do código pelos tokens.
   */
  async resumeSession(): Promise<void> {
    await this.page.goto('/login');
    await this.page.getByRole('button', { name: 'Entrar' }).click();
    await expect(this.page).toHaveURL(/\/inicio$/);
  }
}
