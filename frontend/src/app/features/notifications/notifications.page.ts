import { DatePipe } from '@angular/common';
import { Component, inject } from '@angular/core';
import { RealtimeService } from '../../core/realtime/realtime.service';
import { NotificationsStore } from './data/notifications.store';

/** Central de notificações: o histórico (do banco) + o que chega ao vivo pelo SignalR. */
@Component({
  selector: 'app-notifications-page',
  imports: [DatePipe],
  templateUrl: './notifications.page.html',
  styleUrl: './notifications.page.scss',
})
export default class NotificationsPage {
  protected readonly store = inject(NotificationsStore);
  protected readonly realtime = inject(RealtimeService);

  protected readonly liveLabel = {
    connected: 'Ao vivo',
    connecting: 'Conectando…',
    reconnecting: 'Reconectando…',
    disconnected: 'Sem tempo real',
  } as const;
}
