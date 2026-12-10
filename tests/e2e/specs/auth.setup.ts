import { expect, test as setup } from '@playwright/test';
import { DashboardPage } from '../pages/dashboard.page';
import { KeycloakLoginPage } from '../pages/keycloak-login.page';
import { storageStatePath, users } from '../support/users';

/**
 * Preflight: confere o ambiente ANTES de qualquer teste, com mensagens que dizem o que fazer. Sem isso, um
 * `ng serve` antigo (reaproveitado pelo webServer) ou a stack fora do ar viram falhas confusas lá na frente.
 * Sem token, cada rota tem que dar 401 do gateway; 404 ou erro de conexão = proxy desatualizado ou serviço fora.
 */
setup('preflight: front, proxy e gateway no ar', async ({ request }) => {
  for (const path of [
    '/api/v1/accounts',
    '/api/v1/transfers/00000000-0000-0000-0000-000000000000',
    '/api/v1/statements/00000000-0000-0000-0000-000000000000',
    '/api/v1/notifications',
    '/hubs/notifications/negotiate',
  ]) {
    const response = await request
      .post(path, { failOnStatusCode: false })
      .catch((error: Error) => error);
    expect(
      response instanceof Error ? response.message : response.status(),
      `${path} deveria responder 401 (gateway exigindo login). Confira: a stack está no ar (npm run apps:up)? ` +
        'O ng serve na porta 4200 foi aberto antes de mudar o proxy.conf.json? Se sim, reinicie-o.',
    ).toBe(401);
  }
});

/**
 * Projeto "setup" (roda antes dos testes, veja playwright.config.ts):
 * 1. Faz o login COMPLETO de cada usuário, pela página do Keycloak.
 * 2. Garante que cada um tem conta (abre se ainda não tiver).
 * 3. Salva os cookies (storageState). Os testes reaproveitam a sessão do Keycloak e não digitam senha de novo.
 *
 * Por que não salvar o token do app também? O angular-auth-oidc-client guarda os tokens no sessionStorage, que
 * o storageState não leva. Melhor assim: cada teste faz a troca do código pelos tokens de verdade.
 */
for (const user of Object.values(users)) {
  setup(`login e conta: ${user.username}`, async ({ page }) => {
    await new KeycloakLoginPage(page).signIn(user);
    await new DashboardPage(page).ensureAccount();
    await page.context().storageState({ path: storageStatePath(user) });
  });
}
