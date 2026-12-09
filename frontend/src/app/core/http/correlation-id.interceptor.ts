import { HttpInterceptorFn } from '@angular/common/http';

export const CORRELATION_ID_HEADER = 'X-Correlation-Id';

/**
 * Cada requisição sai com um ID único. Nos logs do backend (e no tracing da Fase 8) dá para seguir
 * a mesma requisição por todos os serviços que ela atravessar.
 */
export const correlationIdInterceptor: HttpInterceptorFn = (request, next) =>
  next(request.clone({ setHeaders: { [CORRELATION_ID_HEADER]: crypto.randomUUID() } }));
