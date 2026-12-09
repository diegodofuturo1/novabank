import { Injectable, InjectionToken, inject } from '@angular/core';
import {
  EMPTY,
  Observable,
  catchError,
  filter,
  merge,
  switchMap,
  take,
  timeout,
  timer,
} from 'rxjs';
import { TransfersApi } from '../../../core/api/transfers-api';
import type { Transfer } from '../../../core/api/transfers.models';
import { RealtimeService } from '../../../core/realtime/realtime.service';

export interface TrackingOptions {
  /** Consulta de segurança, caso o push não chegue. */
  pollEveryMs: number;
  /** Desiste de acompanhar (a transferência continua; o usuário será notificado). */
  giveUpAfterMs: number;
}

export const TRACKING_OPTIONS = new InjectionToken<TrackingOptions>('TRACKING_OPTIONS', {
  providedIn: 'root',
  factory: () => ({ pollEveryMs: 5000, giveUpAfterMs: 60000 }),
});

/** A transferência ainda estava em processamento quando o acompanhamento desistiu. */
export class TrackingTimeoutError extends Error {
  constructor() {
    super('A transferência ainda está em processamento.');
    this.name = 'TrackingTimeoutError';
  }
}

/**
 * Acompanha uma transferência até o resultado final (Completed ou Rejected).
 *
 * Dois gatilhos para consultar a Transfers API, combinados com merge:
 *  1. o PUSH do SignalR (a notificação traz o transferId): resposta quase instantânea;
 *  2. uma consulta periódica (polling) de segurança: se o WebSocket caiu ou o push se perdeu, o resultado
 *     ainda aparece, só que um pouco depois.
 * switchMap: se um gatilho chega com uma consulta em andamento, ela é cancelada e começa outra (a mais nova
 * sabe mais). A notificação diz "acabou"; a API diz COMO (o motivo da recusa, por exemplo).
 */
@Injectable({ providedIn: 'root' })
export class TransferTracker {
  private readonly api = inject(TransfersApi);
  private readonly realtime = inject(RealtimeService);
  private readonly options = inject(TRACKING_OPTIONS);

  /** Emite UMA vez, com a transferência já finalizada; ou falha com TrackingTimeoutError. */
  track(id: string): Observable<Transfer> {
    const pushed$ = this.realtime.notifications$.pipe(filter((n) => n.transferId === id));
    const polled$ = timer(this.options.pollEveryMs, this.options.pollEveryMs);

    return merge(pushed$, polled$).pipe(
      // Uma consulta que falhou (rede) não encerra o acompanhamento: o próximo gatilho tenta de novo
      switchMap(() => this.api.get(id).pipe(catchError(() => EMPTY))),
      filter((transfer) => transfer.status !== 'Requested'),
      take(1),
      timeout({
        first: this.options.giveUpAfterMs,
        with: () => {
          throw new TrackingTimeoutError();
        },
      }),
    );
  }
}
