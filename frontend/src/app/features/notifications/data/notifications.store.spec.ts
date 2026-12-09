import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { NotificationsApi } from '../../../core/api/notifications-api';
import { ApiError } from '../../../core/api/api-error';
import { aNotification } from '../../../testing/fixtures';
import { NotificationsStore } from './notifications.store';

describe('NotificationsStore', () => {
  const api = { list: vi.fn(), markRead: vi.fn(), markAllRead: vi.fn() };
  let store: InstanceType<typeof NotificationsStore>;

  beforeEach(() => {
    vi.resetAllMocks();
    TestBed.configureTestingModule({ providers: [{ provide: NotificationsApi, useValue: api }] });
    store = TestBed.inject(NotificationsStore);
  });

  const loadWith = async (...items: ReturnType<typeof aNotification>[]) => {
    api.list.mockReturnValue(of({ items, unreadCount: items.filter((n) => !n.readAt).length }));
    await store.load();
  };

  it('carrega a central da API', async () => {
    await loadWith(
      aNotification({ id: 'a' }),
      aNotification({ id: 'b', readAt: '2026-12-09T10:00:00Z' }),
    );

    expect(store.items()).toHaveLength(2);
    expect(store.unreadCount()).toBe(1);
    expect(store.status()).toBe('loaded');
  });

  it('push novo entra no topo e conta como não lido; repetido é ignorado', async () => {
    await loadWith(aNotification({ id: 'a' }));

    expect(store.receive(aNotification({ id: 'b' }))).toBe(true);
    expect(store.receive(aNotification({ id: 'b' }))).toBe(false);

    expect(store.items().map((n) => n.id)).toEqual(['b', 'a']);
    expect(store.unreadCount()).toBe(2);
  });

  it('o badge não cresce além de "9+"', () => {
    for (let i = 0; i < 12; i++) store.receive(aNotification({ id: `n${i}` }));
    expect(store.unreadLabel()).toBe('9+');
  });

  it('marcar como lida é otimista', async () => {
    await loadWith(aNotification({ id: 'a' }));
    api.markRead.mockReturnValue(of(undefined));

    await store.markRead('a');

    expect(api.markRead).toHaveBeenCalledWith('a');
    expect(store.items()[0].readAt).not.toBeNull();
    expect(store.unreadCount()).toBe(0);
  });

  it('se a API falhar ao marcar, desfaz a mudança', async () => {
    await loadWith(aNotification({ id: 'a' }));
    api.markRead.mockReturnValue(throwError(() => new ApiError(500, 'falhou')));

    await store.markRead('a');

    expect(store.items()[0].readAt).toBeNull();
    expect(store.unreadCount()).toBe(1);
  });

  it('marcar todas zera o contador', async () => {
    await loadWith(aNotification({ id: 'a' }), aNotification({ id: 'b' }));
    api.markAllRead.mockReturnValue(of(undefined));

    await store.markAllRead();

    expect(store.unreadCount()).toBe(0);
    expect(store.items().every((n) => n.readAt)).toBe(true);
  });
});
