import { computed, inject } from '@angular/core';
import { patchState, signalStore, withComputed, withMethods, withState } from '@ngrx/signals';
import { firstValueFrom } from 'rxjs';
import { NotificationsApi } from '../../../core/api/notifications-api';
import type { AppNotification } from '../../../core/api/notifications.models';

const MAX_ITEMS = 50;

interface NotificationsState {
  items: AppNotification[];
  /** Total de não lidas no servidor (pode haver mais do que as carregadas). */
  unreadCount: number;
  status: 'idle' | 'loading' | 'loaded' | 'error';
}

/**
 * Central de notificações. Duas fontes alimentam a mesma lista:
 * - a API (ao abrir o app e ao reconectar o tempo real): a verdade, guardada no banco;
 * - o push do SignalR: chega na hora, mas pode faltar (app fechado, conexão caiu) ou repetir.
 * Por isso receive() ignora id repetido: o mesmo aviso pode chegar pelos dois caminhos.
 */
export const NotificationsStore = signalStore(
  { providedIn: 'root' },
  withState<NotificationsState>({ items: [], unreadCount: 0, status: 'idle' }),
  withComputed(({ items, unreadCount }) => ({
    hasUnread: computed(() => unreadCount() > 0),
    /** Para o badge: "9+" em vez de números grandes que quebram o layout. */
    unreadLabel: computed(() => (unreadCount() > 9 ? '9+' : String(unreadCount()))),
    isEmpty: computed(() => items().length === 0),
  })),
  withMethods((store, api = inject(NotificationsApi)) => {
    const setRead = (id: string, readAt: string | null): void =>
      patchState(store, {
        items: store.items().map((n) => (n.id === id ? { ...n, readAt } : n)),
      });

    return {
      async load(): Promise<void> {
        patchState(store, { status: store.status() === 'loaded' ? 'loaded' : 'loading' });
        try {
          const list = await firstValueFrom(api.list(MAX_ITEMS));
          patchState(store, { items: list.items, unreadCount: list.unreadCount, status: 'loaded' });
        } catch {
          patchState(store, { status: 'error' });
        }
      },

      /** Chegou pelo SignalR. Devolve false se já estava na lista (repetida). */
      receive(notification: AppNotification): boolean {
        if (store.items().some((n) => n.id === notification.id)) return false;
        patchState(store, {
          items: [notification, ...store.items()].slice(0, MAX_ITEMS),
          unreadCount: store.unreadCount() + (notification.readAt ? 0 : 1),
        });
        return true;
      },

      /**
       * Atualização OTIMISTA: a tela muda na hora e a API é chamada depois.
       * Se a API falhar, desfaz, para a tela não mentir sobre o estado do servidor.
       */
      async markRead(id: string): Promise<void> {
        const item = store.items().find((n) => n.id === id);
        if (!item || item.readAt) return;

        setRead(id, new Date().toISOString());
        patchState(store, { unreadCount: Math.max(0, store.unreadCount() - 1) });
        try {
          await firstValueFrom(api.markRead(id));
        } catch {
          setRead(id, null);
          patchState(store, { unreadCount: store.unreadCount() + 1 });
        }
      },

      async markAllRead(): Promise<void> {
        const before = { items: store.items(), unreadCount: store.unreadCount() };
        const now = new Date().toISOString();
        patchState(store, {
          items: store.items().map((n) => (n.readAt ? n : { ...n, readAt: now })),
          unreadCount: 0,
        });
        try {
          await firstValueFrom(api.markAllRead());
        } catch {
          patchState(store, before);
        }
      },

      reset(): void {
        patchState(store, { items: [], unreadCount: 0, status: 'idle' });
      },
    };
  }),
);
