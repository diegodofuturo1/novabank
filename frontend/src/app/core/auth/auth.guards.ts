import { inject } from '@angular/core';
import { CanMatchFn, Router, UrlTree } from '@angular/router';
import { AuthStore, Role } from './auth.store';

/**
 * Guards funcionais (sem classe). Usamos canMatch em vez de canActivate: se a rota não "casa",
 * o Angular nem baixa o código lazy dela. Quem não é admin não faz download do módulo admin.
 */
export const authGuard: CanMatchFn = (_route, segments) => {
  if (inject(AuthStore).isAuthenticated()) return true;

  const returnUrl = '/' + segments.map((segment) => segment.path).join('/');
  return inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl } });
};

/** Tela de login só para quem ainda não entrou. */
export const guestGuard: CanMatchFn = () =>
  inject(AuthStore).isAuthenticated() ? inject(Router).createUrlTree(['/inicio']) : true;

/** Fábrica de guard: roleGuard('admin'). */
export const roleGuard =
  (...roles: Role[]): CanMatchFn =>
  () =>
    inject(AuthStore).hasRole(roles) || inject(Router).createUrlTree(['/inicio']);

/**
 * Destino da rota /callback (volta do Keycloak). Quando o roteador chega aqui, o
 * withAppInitializerAuthCheck() já trocou o ?code=... pelos tokens, antes da primeira navegação.
 * Deu certo: vai para onde o usuário queria ir. Falhou (state inválido, code expirado): volta ao login.
 */
export const authCallbackRedirect = (): UrlTree | string => {
  const auth = inject(AuthStore);
  return auth.isAuthenticated()
    ? auth.consumeReturnUrl()
    : inject(Router).createUrlTree(['/login'], { queryParams: { falha: 1 } });
};
