import { defineConfig, devices } from '@playwright/test';

const CI = !!process.env.CI;
const baseURL = process.env.E2E_BASE_URL ?? 'http://localhost:4200';

/**
 * E2E de verdade: navegador → Angular → gateway → APIs → Kafka/RabbitMQ → bancos, com login no Keycloak.
 * Nada é simulado. Pré-requisito: a stack no ar (npm run apps:up, na raiz). O front sobe sozinho (webServer).
 */
export default defineConfig({
  testDir: './specs',
  outputDir: './test-results',

  // Os testes compartilham os mesmos usuários (e contas) do Keycloak: em série, um não mexe no saldo do outro
  // no meio de uma conferência. Paralelismo aqui exigiria um usuário por worker.
  fullyParallel: false,
  workers: 1,

  // test.only esquecido no código quebra o CI em vez de rodar só um teste e "passar"
  forbidOnly: CI,

  // No CI, 1 nova tentativa: o trace dessa tentativa (on-first-retry) mostra o que aconteceu na falha.
  // Um teste que só passa na segunda é "flaky" e aparece marcado no relatório, não escondido.
  retries: CI ? 1 : 0,

  // A saga é assíncrona (Kafka + antifraude + débito/crédito): os passos que esperam por ela usam
  // timeouts próprios, maiores. O teste inteiro tem 2 min de folga.
  timeout: 120_000,
  expect: { timeout: 10_000 },

  reporter: CI
    ? [['github'], ['html', { open: 'never' }], ['list']]
    : [['list'], ['html', { open: 'never' }]],

  use: {
    baseURL,
    locale: 'pt-BR',
    timezoneId: 'America/Sao_Paulo',
    // O trace é a "caixa-preta" da falha: DOM, screenshots de cada ação, rede e console (npx playwright
    // show-trace). Cobre o que um vídeo mostraria, e mais: por isso não gravamos vídeo.
    trace: CI ? 'on-first-retry' : 'retain-on-failure',
    screenshot: 'only-on-failure',
  },

  projects: [
    // 1º: entra no Keycloak com cada usuário e guarda os cookies da sessão (veja specs/auth.setup.ts)
    { name: 'setup', testMatch: /auth\.setup\.ts/, use: { channel: process.env.E2E_CHANNEL } },
    {
      name: 'chromium',
      // E2E_CHANNEL=chrome (ou msedge) usa o navegador já instalado na máquina, sem baixar o Chromium
      use: { ...devices['Desktop Chrome'], channel: process.env.E2E_CHANNEL },
      dependencies: ['setup'],
    },
  ],

  // Sobe o front (ng serve, com proxy para o gateway em :5100). Localmente reaproveita um já aberto.
  webServer: process.env.E2E_BASE_URL
    ? undefined
    : {
        command: 'npm start',
        cwd: '../../frontend',
        url: baseURL,
        reuseExistingServer: !CI,
        timeout: 180_000,
        stdout: 'ignore',
        stderr: 'pipe',
      },
});
