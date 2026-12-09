import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from './api-config';
import type { Transfer, TransferRequest } from './transfers.models';

export const IDEMPOTENCY_KEY_HEADER = 'Idempotency-Key';

/** Cliente da Transfers API. */
@Injectable({ providedIn: 'root' })
export class TransfersApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${inject(API_BASE_URL)}/transfers`;

  /**
   * Pede a transferência. A API responde 202 (aceito, ainda não processado).
   * A MESMA chave de idempotência deve ser reenviada numa nova tentativa: se o primeiro pedido chegou e só
   * a resposta se perdeu, o servidor devolve o resultado guardado em vez de transferir duas vezes.
   */
  request(request: TransferRequest, idempotencyKey: string): Observable<Transfer> {
    return this.http.post<Transfer>(this.baseUrl, request, {
      headers: { [IDEMPOTENCY_KEY_HEADER]: idempotencyKey },
    });
  }

  get(id: string): Observable<Transfer> {
    return this.http.get<Transfer>(`${this.baseUrl}/${id}`);
  }
}
