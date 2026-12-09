import { InjectionToken } from '@angular/core';

/**
 * URL base das APIs. Em desenvolvimento é relativa: o proxy do `ng serve` (proxy.conf.json)
 * encaminha /api para a Accounts API, então o navegador não faz requisição cross-origin (sem CORS).
 * Na Fase 3 o mesmo caminho passa a apontar para o API Gateway.
 */
export const API_BASE_URL = new InjectionToken<string>('API_BASE_URL', {
  providedIn: 'root',
  factory: () => '/api/v1',
});
