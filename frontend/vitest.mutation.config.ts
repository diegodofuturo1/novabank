import { defineConfig } from 'vitest/config';

/**
 * Vitest SÓ para o teste de mutação (Stryker JS). Os testes normais rodam pelo builder do Angular
 * (`ng test`), que compila os componentes e não expõe um config que o Stryker consiga usar.
 *
 * Aqui entram apenas os specs de código puro (funções, validadores, pipes): rodam em Node, sem TestBed e sem
 * DOM, em milissegundos. É o que torna viável rodar a suíte uma vez por mutante.
 */
export default defineConfig({
  test: {
    environment: 'node',
    include: [
      'src/app/shared/utils/**/*.spec.ts',
      'src/app/shared/validators/**/*.spec.ts',
      'src/app/shared/pipes/**/*.spec.ts',
    ],
    globals: true,
    // @angular/forms vem pré-compilado parcialmente: sem o build do Angular (que roda o "linker"), ele precisa
    // do compilador JIT carregado para terminar a compilação em tempo de execução
    setupFiles: ['@angular/compiler'],
  },
});
