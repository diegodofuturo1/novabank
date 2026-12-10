import { test as base, type BrowserContext, type Page } from '@playwright/test';
import { KeycloakLoginPage } from '../pages/keycloak-login.page';
import { storageStatePath, type User } from './users';

interface Fixtures {
  /**
   * Abre um navegador (contexto) já logado como o usuário. Cada usuário tem o seu contexto, isolado: dá para ter
   * Ana e Bruno no mesmo teste, como duas pessoas em computadores diferentes.
   */
  loginAs: (user: User) => Promise<Page>;
}

export const test = base.extend<Fixtures>({
  loginAs: async ({ browser, baseURL }, use) => {
    const contexts: BrowserContext[] = [];

    await use(async (user) => {
      // Os cookies do Keycloak (salvos pelo auth.setup.ts) dispensam a senha: o login é só o redirect do SSO
      const context = await browser.newContext({ baseURL, storageState: storageStatePath(user) });
      contexts.push(context);
      const page = await context.newPage();
      await new KeycloakLoginPage(page).resumeSession();
      return page;
    });

    // Teardown: roda depois do teste, passe ou falhe
    await Promise.all(contexts.map((context) => context.close()));
  },
});

export { expect } from '@playwright/test';
