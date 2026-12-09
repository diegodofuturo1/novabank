import { Injectable, InjectionToken, inject, signal } from '@angular/core';
// Só TIPOS: "import type" some na compilação. O código do SignalR é carregado sob demanda (ver a fábrica).
import type { HubConnection } from '@microsoft/signalr';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { Observable, Subject, firstValueFrom } from 'rxjs';
import type { AppNotification } from '../api/notifications.models';

/** Endereço do hub (o gateway encaminha /hubs para a Notifications API, inclusive o WebSocket). */
export const NOTIFICATIONS_HUB_URL = new InjectionToken<string>('NOTIFICATIONS_HUB_URL', {
  providedIn: 'root',
  factory: () => '/hubs/notifications',
});

/** O pedaço do HubConnection que usamos. Os testes trocam por um dublê (sem WebSocket). */
export type RealtimeConnection = Pick<
  HubConnection,
  'on' | 'start' | 'stop' | 'onreconnecting' | 'onreconnected' | 'onclose' | 'state'
>;

export type ConnectionFactory = (
  url: string,
  accessTokenFactory: () => Promise<string>,
) => Promise<RealtimeConnection>;

/**
 * Fábrica padrão: SignalR com reconexão automática (0s, 2s, 10s, 30s).
 *
 * - import() dinâmico: a biblioteca (~55 kB) vira um arquivo separado, baixado só na hora de conectar.
 *   Ela não entra no bundle inicial e não atrasa a primeira pintura da tela.
 * - O token vai na query string (?access_token=): o navegador não deixa colocar header Authorization no
 *   WebSocket. Por isso o backend só aceita token na URL nas rotas /hubs.
 */
export const REALTIME_CONNECTION_FACTORY = new InjectionToken<ConnectionFactory>(
  'REALTIME_CONNECTION_FACTORY',
  {
    providedIn: 'root',
    factory: () => async (url, accessTokenFactory) => {
      const { HubConnectionBuilder, LogLevel } = await import('@microsoft/signalr');
      return new HubConnectionBuilder()
        .withUrl(url, { accessTokenFactory })
        .withAutomaticReconnect([0, 2000, 10000, 30000])
        .configureLogging(LogLevel.Warning)
        .build();
    },
  },
);

export type RealtimeStatus = 'disconnected' | 'connecting' | 'connected' | 'reconnecting';

/** Método que o servidor chama no cliente (NotificationsHub.NotificationMethod). */
export const NOTIFICATION_METHOD = 'notification';

/** Esperas entre tentativas da PRIMEIRA conexão (a reconexão automática só vale depois de conectar). */
export const START_RETRY_DELAYS_MS = [2000, 5000, 15000, 30000];

/**
 * Conexão em tempo real com a Notifications API (SignalR sobre WebSocket).
 *
 * É "melhor esforço": se cair, o app continua funcionando. A central lê do banco pela API e o
 * acompanhamento de transferência também consulta a Transfers API. O push só deixa tudo mais rápido.
 * Ao reconectar, `reconnected$` avisa para quem quiser buscar o que perdeu enquanto estava fora.
 */
@Injectable({ providedIn: 'root' })
export class RealtimeService {
  private readonly oidc = inject(OidcSecurityService);
  private readonly url = inject(NOTIFICATIONS_HUB_URL);
  private readonly createConnection = inject(REALTIME_CONNECTION_FACTORY);

  /** Cada connect() ganha um número; uma conexão de um connect() antigo (já desfeito) é descartada. */
  private session = 0;
  private active = false;
  private connection: RealtimeConnection | null = null;
  private retryTimer: ReturnType<typeof setTimeout> | undefined;
  private readonly incoming = new Subject<AppNotification>();
  private readonly reconnectedSubject = new Subject<void>();
  private readonly state = signal<RealtimeStatus>('disconnected');

  readonly status = this.state.asReadonly();
  readonly notifications$: Observable<AppNotification> = this.incoming.asObservable();
  readonly reconnected$: Observable<void> = this.reconnectedSubject.asObservable();

  /** Idempotente: chamar duas vezes não abre duas conexões. */
  connect(): void {
    if (this.active) return;
    this.active = true;
    void this.open(++this.session);
  }

  async disconnect(): Promise<void> {
    this.active = false;
    this.session++;
    clearTimeout(this.retryTimer);
    const connection = this.connection;
    this.connection = null;
    this.state.set('disconnected');
    // 'Disconnected' em texto (é o valor do enum HubConnectionState): importar o enum traria a biblioteca inteira
    if (connection && connection.state !== 'Disconnected') {
      await connection.stop();
    }
  }

  private async open(session: number): Promise<void> {
    this.state.set('connecting');
    let connection: RealtimeConnection;
    try {
      // Função, não valor: a cada (re)conexão pega o token atual (ele é renovado em segundo plano)
      connection = await this.createConnection(this.url, () =>
        firstValueFrom(this.oidc.getAccessToken()),
      );
    } catch {
      if (session === this.session) this.state.set('disconnected'); // não baixou a biblioteca (offline)
      this.active = false;
      return;
    }
    if (session !== this.session) return; // disconnect() enquanto a biblioteca baixava

    connection.on(NOTIFICATION_METHOD, (notification: AppNotification) =>
      this.incoming.next(notification),
    );
    connection.onreconnecting(() => this.state.set('reconnecting'));
    connection.onreconnected(() => {
      this.state.set('connected');
      this.reconnectedSubject.next();
    });
    // Desistiu de reconectar: fica desconectado; a central ainda funciona pela API
    connection.onclose(() => {
      if (session === this.session) this.state.set('disconnected');
    });

    this.connection = connection;
    await this.start(connection, session, 0);
  }

  private async start(
    connection: RealtimeConnection,
    session: number,
    attempt: number,
  ): Promise<void> {
    this.state.set('connecting');
    try {
      await connection.start();
      if (session === this.session) this.state.set('connected');
    } catch {
      if (session !== this.session) return; // desconectado no meio do caminho
      this.state.set('disconnected');
      const delay = START_RETRY_DELAYS_MS[attempt];
      if (delay !== undefined) {
        this.retryTimer = setTimeout(
          () => void this.start(connection, session, attempt + 1),
          delay,
        );
      }
    }
  }
}
