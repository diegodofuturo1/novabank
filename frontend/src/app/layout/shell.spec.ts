import { signal } from '@angular/core';
import { provideRouter } from '@angular/router';
import { render, screen } from '@testing-library/angular';
import { Subject, of } from 'rxjs';
import { NotificationsApi } from '../core/api/notifications-api';
import type { AppNotification } from '../core/api/notifications.models';
import { NotificationService } from '../core/notifications/notification.service';
import { RealtimeService } from '../core/realtime/realtime.service';
import { FakeOidc, provideFakeOidc } from '../testing/fake-oidc';
import { aNotification } from '../testing/fixtures';
import { Shell } from './shell';

async function setup() {
  const oidc = new FakeOidc();
  oidc.signIn();
  const push = new Subject<AppNotification>();
  const reconnected = new Subject<void>();
  const realtime = {
    connect: vi.fn(),
    disconnect: vi.fn(async () => undefined),
    status: signal('connected'),
    notifications$: push.asObservable(),
    reconnected$: reconnected.asObservable(),
  };
  const api = { list: vi.fn(() => of({ items: [], unreadCount: 0 })) };
  const toasts = { success: vi.fn(), error: vi.fn() };

  const view = await render(Shell, {
    providers: [
      provideRouter([]),
      provideFakeOidc(oidc),
      { provide: RealtimeService, useValue: realtime },
      { provide: NotificationsApi, useValue: api },
      { provide: NotificationService, useValue: toasts },
    ],
  });
  return { view, realtime, push, reconnected, api, toasts };
}

describe('Shell (tempo real)', () => {
  it('conecta no hub e carrega a central ao entrar', async () => {
    const { realtime, api } = await setup();
    expect(realtime.connect).toHaveBeenCalled();
    expect(api.list).toHaveBeenCalled();
  });

  it('push vira toast e incrementa o contador do sino (sem repetir)', async () => {
    const { push, toasts, view } = await setup();

    push.next(aNotification({ id: 'x' }));
    push.next(aNotification({ id: 'x' }));
    view.detectChanges();

    expect(toasts.success).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('link', { name: 'Notificações, 1 não lidas' })).toBeTruthy();
  });

  it('recusa aparece como toast de erro', async () => {
    const { push, toasts } = await setup();
    push.next(
      aNotification({ id: 'y', kind: 'transfer_rejected', title: 'Transferência recusada' }),
    );
    expect(toasts.error).toHaveBeenCalledWith(expect.stringContaining('Transferência recusada'));
  });

  it('ao reconectar, recarrega a central (pode ter perdido avisos)', async () => {
    const { reconnected, api } = await setup();
    reconnected.next();
    expect(api.list).toHaveBeenCalledTimes(2);
  });

  it('desconecta ao sair da área logada', async () => {
    const { view, realtime } = await setup();
    view.fixture.destroy();
    expect(realtime.disconnect).toHaveBeenCalled();
  });
});
