import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { API_BASE_URL } from '../api/api-config';
import { ApiError } from '../api/api-error';
import { AuthStore } from '../auth/auth.store';
import { NotificationService } from '../notifications/notification.service';

/**
 * Normaliza todo erro HTTP da nossa API em ApiError.
 * - Falha de rede e 5xx: o próprio interceptor avisa o usuário (o componente não tem o que fazer).
 * - 401: o token não vale mais (expirou e não renovou, foi revogado). Encerra a sessão local e volta
 *   ao login, guardando onde o usuário estava.
 * - 429: limite de requisições do gateway; avisa para aguardar.
 * - Demais 4xx: regra de negócio, validação ou permissão. Ficam com o componente, que sabe o contexto.
 */
export const errorInterceptor: HttpInterceptorFn = (request, next) => {
  const notifications = inject(NotificationService);
  const router = inject(Router);
  const auth = inject(AuthStore);
  const isApiRequest = request.url.startsWith(inject(API_BASE_URL));

  return next(request).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || !isApiRequest) {
        return throwError(() => error);
      }

      const apiError = ApiError.from(error);
      if (apiError.status === 401) {
        auth.endLocalSession();
        notifications.error('Sua sessão expirou. Entre novamente.');
        void router.navigate(['/login'], { queryParams: { returnUrl: router.url } });
      } else if (apiError.status === 429) {
        notifications.error('Muitas tentativas seguidas. Aguarde alguns segundos e tente de novo.');
      } else if (apiError.isNetworkError || apiError.isServerError) {
        notifications.error(apiError.message);
      }
      return throwError(() => apiError);
    }),
  );
};
