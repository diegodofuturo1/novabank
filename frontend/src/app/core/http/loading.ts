import { HttpContextToken, HttpInterceptorFn } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { finalize } from 'rxjs';

/** Requisições silenciosas (ex.: polling) passam `context: new HttpContext().set(SKIP_LOADING, true)`. */
export const SKIP_LOADING = new HttpContextToken<boolean>(() => false);

/** Contador de requisições em andamento. A barra de progresso global lê `isLoading`. */
@Injectable({ providedIn: 'root' })
export class LoadingService {
  private readonly pending = signal(0);

  readonly isLoading = computed(() => this.pending() > 0);

  start(): void {
    this.pending.update((count) => count + 1);
  }

  stop(): void {
    this.pending.update((count) => Math.max(0, count - 1));
  }
}

export const loadingInterceptor: HttpInterceptorFn = (request, next) => {
  if (request.context.get(SKIP_LOADING)) {
    return next(request);
  }

  const loading = inject(LoadingService);
  loading.start();
  // finalize roda no sucesso, no erro e no cancelamento (unsubscribe): o contador nunca fica "preso".
  return next(request).pipe(finalize(() => loading.stop()));
};
