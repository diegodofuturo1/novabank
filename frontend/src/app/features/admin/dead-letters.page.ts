import { Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { NotificationsApi } from '../../core/api/notifications-api';
import type { DeadLetterQueue } from '../../core/api/notifications.models';
import { NotificationService } from '../../core/notifications/notification.service';
import { AdminNav } from './admin-nav';

/** Nome amigável de cada fila de trabalho. */
const QUEUE_LABELS: Record<string, string> = {
  'notifications.email': 'E-mail',
  'notifications.push': 'Push (tempo real)',
};

/**
 * Operação das DLQs (dead letter queues) da Notifications. Uma mensagem vai para a DLQ quando falhou em
 * todas as tentativas (ex.: servidor de e-mail fora do ar por mais tempo que o retry cobre). Ela fica
 * parada, sem se perder; depois que a causa é corrigida, o admin reprocessa daqui (volta para a fila de trabalho).
 */
@Component({
  selector: 'app-dead-letters-page',
  imports: [AdminNav],
  templateUrl: './dead-letters.page.html',
})
export default class DeadLettersPage {
  private readonly api = inject(NotificationsApi);
  private readonly toasts = inject(NotificationService);

  protected readonly queues = signal<DeadLetterQueue[]>([]);
  protected readonly status = signal<'loading' | 'loaded' | 'error'>('loading');
  /** Fila aguardando o segundo clique ("tem certeza?"). Reprocessar é uma ação em massa. */
  protected readonly confirming = signal<string | null>(null);
  protected readonly replaying = signal<string | null>(null);
  protected readonly total = computed(() => this.queues().reduce((sum, q) => sum + q.messages, 0));

  constructor() {
    void this.refresh();
  }

  protected label(queue: string): string {
    return QUEUE_LABELS[queue] ?? queue;
  }

  protected async refresh(): Promise<void> {
    this.status.set('loading');
    try {
      this.queues.set(await firstValueFrom(this.api.deadLetters()));
      this.status.set('loaded');
    } catch {
      this.status.set('error');
    }
  }

  protected async replay(queue: string): Promise<void> {
    if (this.confirming() !== queue) {
      this.confirming.set(queue);
      return;
    }
    this.confirming.set(null);
    this.replaying.set(queue);
    try {
      const result = await firstValueFrom(this.api.replay(queue));
      this.toasts.success(
        `${result.replayed} mensagem(ns) de ${this.label(queue)} devolvida(s) para a fila.`,
      );
      await this.refresh();
    } catch {
      this.toasts.error(`Não foi possível reprocessar ${this.label(queue)}.`);
    } finally {
      this.replaying.set(null);
    }
  }
}
