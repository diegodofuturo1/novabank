// @ts-check
/**
 * Teste de mutação do front (Stryker JS). Rodar: npm run test:mutation
 *
 * O Stryker altera o código de propósito (troca `>` por `>=`, apaga uma condição, inverte um `if`...) e roda os
 * testes de novo para cada alteração (mutante). Se algum teste falha, o mutante "morreu": os testes perceberam.
 * Se todos passam, ele "sobreviveu": aquela linha é executada pelos testes, mas nenhum confere o resultado dela.
 *
 * @type {import('@stryker-mutator/api/core').PartialStrykerOptions}
 */
export default {
  testRunner: 'vitest',
  // related: false roda todos os specs do config (são poucos e rápidos). O "related" do Vitest não achava os
  // specs no Windows; a escolha por mutante continua vindo do coverageAnalysis: 'perTest'
  vitest: { configFile: 'vitest.mutation.config.ts', related: false },
  plugins: ['@stryker-mutator/vitest-runner'],

  // As regras puras que mais importam num banco: CPF, dinheiro, validadores e formatação
  mutate: [
    'src/app/shared/utils/**/*.ts',
    'src/app/shared/validators/**/*.ts',
    'src/app/shared/pipes/**/*.ts',
    '!src/**/*.spec.ts',
  ],

  // Só roda, para cada mutante, os testes que passam pela linha alterada
  coverageAnalysis: 'perTest',

  reporters: ['clear-text', 'progress', 'html', 'json'],
  htmlReporter: { fileName: 'reports/mutation/index.html' },
  jsonReporter: { fileName: 'reports/mutation/mutation.json' },

  // break: abaixo disso o comando falha (é o que o CI usa). high/low: só as cores do relatório
  thresholds: { high: 95, low: 90, break: 90 },

  tempDirName: '.stryker-tmp',
  cleanTempDir: 'always',
};
