import { expect, type Locator, type Page } from '@playwright/test';
import { AccountPage } from './account.page';

/** Início: os cartões das contas do cliente, ou o convite para abrir a primeira. */
export class DashboardPage {
  constructor(private readonly page: Page) {}

  // Getters (e não campos inicializados): campos de classe rodam antes do construtor atribuir `page`
  private get accountCard(): Locator {
    return this.page.getByRole('article', { name: 'Conta corrente' });
  }

  private get openAccountLink(): Locator {
    return this.page.getByRole('link', { name: 'Abrir minha conta' });
  }

  async goto(): Promise<void> {
    await this.page.goto('/inicio');
  }

  /** Abre a conta do usuário se ele ainda não tiver (cada CPF tem no máximo uma). Idempotente. */
  async ensureAccount(): Promise<void> {
    await this.goto();
    // Espera a lista carregar: aparece o cartão OU o convite, nunca os dois
    await expect(this.accountCard.or(this.openAccountLink)).toBeVisible();
    if (await this.accountCard.isVisible()) {
      return;
    }

    await this.openAccountLink.click();
    // CPF e nome já vêm do token do Keycloak; o cliente só confirma
    await this.page.getByRole('button', { name: 'Abrir conta' }).click();
    await expect(
      this.page.getByRole('status').filter({ hasText: /aberta com sucesso/ }),
    ).toBeVisible();
    await expect(this.page).toHaveURL(AccountPage.url);
  }

  /** Entra na conta pelo cartão, como o usuário faria. */
  async openAccount(): Promise<AccountPage> {
    await this.goto();
    await this.accountCard.getByRole('link', { name: 'Depositar ou sacar' }).click();
    return AccountPage.current(this.page);
  }
}
