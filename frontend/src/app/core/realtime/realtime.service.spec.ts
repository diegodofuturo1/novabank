import { TestBed } from '@angular/core/testing';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { of } from 'rxjs';
import type { AppNotification } from '../api/notifications.models';
import {
  NOTIFICATION_METHOD,
  REALTIME_CONNECTION_FACTORY,
  RealtimeService,
  START_RETRY_DELAYS_MS,
} from './realtime.service';

/** Dublê do HubConnection: guarda os handlers para o teste "fazer o servidor falar". */
class FakeConnection {
  state = 'Disconnected';
  handlers = new Map<string, (...args: unknown[]) => void>();
  reconnecting?: () => void;
  reconnected?: () => void;
  closed?: () => void;
  start = vi.fn(async () => {
    this.state = 'Connected';
  });
  stop = vi.fn(async () => {
    this.state = 'Disconnected';
  });
  on(method: string, handler: (...args: unknown[]) => void) {
    this.handlers.set(method, handler);
  }
  onreconnecting(cb: () => void) {
    this.reconnecting = cb;
  }
  onreconnected(cb: () => void) {
    this.reconnected = cb;
  }
  onclose(cb: () => void) {
    this.closed = cb;
  }
}

describe('RealtimeService', () => {
  let connection: FakeConnection;
  let factory: ReturnType<typeof vi.fn>;
  let service: RealtimeService;

  beforeEach(() => {
    connection = new FakeConnection();
    factory = vi.fn(async () => connection);
    TestBed.configureTestingModule({
      providers: [
        { provide: REALTIME_CONNECTION_FACTORY, useValue: factory },
        { provide: OidcSecurityService, useValue: { getAccessToken: () => of('token-123') } },
      ],
    });
    service = TestBed.inject(RealtimeService);
  });

  afterEach(() => vi.useRealTimers());

  it('conecta no hub com o token atual e repassa as notificações recebidas', async () => {
    const received: AppNotification[] = [];
    service.notifications$.subscribe((n) => received.push(n));

    service.connect();
    await vi.waitFor(() => expect(service.status()).toBe('connected'));

    const [url, tokenFactory] = factory.mock.calls[0] as [string, () => Promise<string>];
    expect(url).toBe('/hubs/notifications');
    await expect(tokenFactory()).resolves.toBe('token-123');

    const push = { id: 'n1', title: 'Transferência concluída' } as AppNotification;
    connection.handlers.get(NOTIFICATION_METHOD)!(push);
    expect(received).toEqual([push]);
  });

  it('connect() duas vezes abre uma conexão só', async () => {
    service.connect();
    service.connect();
    await vi.waitFor(() => expect(service.status()).toBe('connected'));
    expect(factory).toHaveBeenCalledTimes(1);
  });

  it('acompanha reconexão e avisa quem precisa buscar o que perdeu', async () => {
    const reconnected = vi.fn();
    service.reconnected$.subscribe(reconnected);
    service.connect();
    await vi.waitFor(() => expect(service.status()).toBe('connected'));

    connection.reconnecting!();
    expect(service.status()).toBe('reconnecting');
    connection.reconnected!();
    expect(service.status()).toBe('connected');
    expect(reconnected).toHaveBeenCalledTimes(1);
  });

  it('se a primeira conexão falha, tenta de novo depois de uma espera', async () => {
    vi.useFakeTimers();
    connection.start.mockRejectedValueOnce(new Error('hub fora do ar'));

    service.connect();
    await vi.advanceTimersByTimeAsync(0);
    expect(service.status()).toBe('disconnected');
    expect(connection.start).toHaveBeenCalledTimes(1);

    await vi.advanceTimersByTimeAsync(START_RETRY_DELAYS_MS[0]);
    expect(connection.start).toHaveBeenCalledTimes(2);
    expect(service.status()).toBe('connected');
  });

  it('disconnect() encerra a conexão e permite conectar de novo', async () => {
    service.connect();
    await vi.waitFor(() => expect(service.status()).toBe('connected'));

    await service.disconnect();

    expect(connection.stop).toHaveBeenCalled();
    expect(service.status()).toBe('disconnected');
    service.connect();
    await vi.waitFor(() => expect(factory).toHaveBeenCalledTimes(2));
  });

  it('disconnect() enquanto a biblioteca ainda baixa: a conexão que chegar depois é descartada', async () => {
    let resolve!: (c: FakeConnection) => void;
    factory.mockImplementationOnce(() => new Promise((r) => (resolve = r)));

    service.connect();
    await service.disconnect();
    resolve(connection);
    await Promise.resolve();

    expect(connection.start).not.toHaveBeenCalled();
    expect(service.status()).toBe('disconnected');
  });
});
