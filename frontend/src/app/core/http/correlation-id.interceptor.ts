import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { API_BASE_URL } from '../api/api-config';

export const CORRELATION_ID_HEADER = 'X-Correlation-Id';

/**
 * Cada requisição à NOSSA API sai com um ID único. Nos logs do gateway e dos serviços dá para seguir
 * a mesma operação por todos os serviços que ela atravessar.
 *
 * Só para a API: um header customizado numa chamada a outro domínio (ex.: renovar o token no Keycloak)
 * dispara um preflight de CORS que aquele servidor recusaria.
 */
export const correlationIdInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith(inject(API_BASE_URL))) {
    return next(request);
  }
  return next(request.clone({ setHeaders: { [CORRELATION_ID_HEADER]: crypto.randomUUID() } }));
};
