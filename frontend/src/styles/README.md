# Estilos (Sass 7-1 adaptado)

| Pasta         | Conteúdo                                                                      | Gera CSS? |
| ------------- | ----------------------------------------------------------------------------- | --------- |
| `abstracts/`  | Tokens (espaço, tipografia, raio), breakpoints e mixins                       | Não       |
| `themes/`     | Cores como CSS custom properties: tema claro, escuro e `prefers-color-scheme` | Sim       |
| `base/`       | Reset e tipografia                                                            | Sim       |
| `layout/`     | Estrutura de página, grade, stack                                             | Sim       |
| `components/` | Blocos visuais reutilizáveis em BEM (`.btn`, `.card`, `.field`, `.table`)     | Sim       |
| `utilities/`  | Classes utilitárias (`.visually-hidden`, `.skip-link`)                        | Sim       |

Das 7 pastas do padrão original, `vendors/` não é usada (sem CSS de terceiros) e `pages/` foi
substituída pelos estilos de cada componente Angular, que já são encapsulados.

Nos componentes, importe só os abstracts (não geram CSS, então não duplicam nada):

```scss
@use 'abstracts' as *;

.saldo {
  padding: space(4);

  @include mq(md) {
    padding: space(6);
  }
}
```

O caminho `abstracts` resolve porque `src/styles` está em `stylePreprocessorOptions.includePaths` no `angular.json`.
