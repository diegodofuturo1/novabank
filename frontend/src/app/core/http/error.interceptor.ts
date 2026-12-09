import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { ApiError } from '../api/api-error';
import { NotificationService } from '../notifications/notification.service';

/**
 * Normaliza todo erro HTTP em ApiError.
 * - Falha de rede e 5xx: o próprio interceptor avisa o usuário (o componente não tem o que fazer).
 * - 4xx: é regra de negócio ou validação, então fica com o componente, que sabe o contexto da tela.
 */
export const errorInterceptor: HttpInterceptorFn = (request, next) => {
  const notifications = inject(NotificationService);

  return next(request).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse)) {
        return throwError(() => error);
      }

      const apiError = ApiError.from(error);
      if (apiError.isNetworkError || apiError.isServerError) {
        notifications.error(apiError.message);
      }
      return throwError(() => apiError);
    }),
  );
};
