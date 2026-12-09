import { render, screen } from '@testing-library/angular';
import userEvent from '@testing-library/user-event';
import { of } from 'rxjs';
import { NotificationsApi } from '../../core/api/notifications-api';
import { RealtimeService } from '../../core/realtime/realtime.service';
import { aNotification } from '../../testing/fixtures';
import { NotificationsStore } from './data/notifications.store';
import NotificationsPage from './notifications.page';

async function setup() {
  const api = {
    list: vi.fn(() =>
      of({
        items: [
          aNotification({ id: 'a', title: 'Transferência concluída' }),
          aNotification({
            id: 'b',
            kind: 'transfer_rejected',
            title: 'Transferência recusada',
            readAt: '2026-12-09T10:00:00Z',
          }),
        ],
        unreadCount: 1,
      }),
    ),
    markRead: vi.fn(() => of(undefined)),
    markAllRead: vi.fn(() => of(undefined)),
  };
  const { fixture } = await render(NotificationsPage, {
    providers: [
      { provide: NotificationsApi, useValue: api },
      { provide: RealtimeService, useValue: { status: () => 'connected' } },
    ],
  });
  await fixture.debugElement.injector.get(NotificationsStore).load();
  fixture.detectChanges();
  return { api, user: userEvent.setup() };
}

describe('NotificationsPage', () => {
  it('lista as notificações e indica o tempo real', async () => {
    await setup();

    expect(screen.getByText('Ao vivo')).toBeTruthy();
    expect(screen.getAllByRole('listitem')).toHaveLength(2);
    expect(screen.getByText('Não lida:', { exact: false })).toBeTruthy();
  });

  it('marca uma notificação como lida', async () => {
    const { api, user } = await setup();

    await user.click(
      screen.getByRole('button', { name: 'Marcar como lida: Transferência concluída' }),
    );

    expect(api.markRead).toHaveBeenCalledWith('a');
    expect(screen.queryByRole('button', { name: /Marcar como lida:/ })).toBeNull();
  });

  it('marca todas como lidas', async () => {
    const { api, user } = await setup();

    await user.click(screen.getByRole('button', { name: 'Marcar todas como lidas' }));

    expect(api.markAllRead).toHaveBeenCalled();
    expect(screen.queryByRole('button', { name: 'Marcar todas como lidas' })).toBeNull();
  });
});
