import { registerLocaleData } from '@angular/common';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import localePt from '@angular/common/locales/pt';
import {
  ApplicationConfig,
  DEFAULT_CURRENCY_CODE,
  LOCALE_ID,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import {
  PreloadAllModules,
  TitleStrategy,
  provideRouter,
  withComponentInputBinding,
  withInMemoryScrolling,
  withPreloading,
  withViewTransitions,
} from '@angular/router';
import {
  authInterceptor,
  provideAuth,
  withAppInitializerAuthCheck,
} from 'angular-auth-oidc-client';
import { routes } from './app.routes';
import { buildAuthConfig } from './core/auth/auth.config';
import { RuntimeConfig } from './core/config/runtime-config';
import { correlationIdInterceptor } from './core/http/correlation-id.interceptor';
import { errorInterceptor } from './core/http/error.interceptor';
import { loadingInterceptor } from './core/http/loading';
import { AppTitleStrategy } from './core/title/app-title.strategy';

// Datas e números no padrão brasileiro (DatePipe, DecimalPipe, CurrencyPipe)
registerLocaleData(localePt);

/**
 * Configuração da aplicação (substitui o antigo AppModule).
 * Angular 22: zoneless e OnPush são o padrão. Sem zone.js, a tela atualiza quando um signal muda,
 * um evento de template dispara ou o async pipe emite.
 *
 * É uma função porque parte da configuração só é conhecida em execução (/config.json, lido no main.ts).
 */
export const buildAppConfig = (runtime: RuntimeConfig): ApplicationConfig => ({
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(
      routes,
      withComponentInputBinding(), // :id e ?returnUrl chegam como input() nos componentes
      withPreloading(PreloadAllModules), // depois de carregar, baixa as outras rotas em segundo plano
      withViewTransitions(), // animação nativa do navegador entre páginas
      withInMemoryScrolling({ scrollPositionRestoration: 'top' }),
    ),
    // OIDC com o Keycloak. O app initializer roda ANTES da primeira navegação: restaura a sessão
    // (ou conclui o login, se a URL tem ?code=...), então guards já sabem se o usuário está logado.
    provideAuth(
      { config: buildAuthConfig(window.location.origin, runtime.authAuthority) },
      withAppInitializerAuthCheck(),
    ),
    // A ordem importa: na ida executam de cima para baixo; na volta (resposta), de baixo para cima.
    // authInterceptor anexa "Authorization: Bearer <access token>" às rotas seguras (/api/).
    provideHttpClient(
      withFetch(),
      withInterceptors([
        authInterceptor(),
        correlationIdInterceptor,
        loadingInterceptor,
        errorInterceptor,
      ]),
    ),
    { provide: TitleStrategy, useClass: AppTitleStrategy },
    { provide: LOCALE_ID, useValue: 'pt-BR' },
    { provide: DEFAULT_CURRENCY_CODE, useValue: 'BRL' },
  ],
});
