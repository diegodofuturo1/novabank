import { MatchersV3 } from '@pact-foundation/pact';
import { firstValueFrom } from 'rxjs';
import { NotificationsApi } from '../notifications-api';
import { isoDateTime, pactWith, States, useMockServer } from './pact';

const { like, uuid, integer, boolean, regex, eachLike, fromProviderState } = MatchersV3;

const NOTIFICATION_ID = '0193a1b2-0000-7000-8000-0000000000a1';
const TRANSFER_ID = '0193a1b2-0000-7000-8000-0000000000f1';
const EMAIL_QUEUE = 'notifications.email';

describe('Contrato novabank-web → notifications-api', () => {
  const pact = pactWith('notifications-api');
  const api = (url: string) => useMockServer(url, NotificationsApi);

  it('lista as notificações e o total de não lidas', () =>
    pact
      .addInteraction()
      .given(States.hasNotifications)
      .uponReceiving('a listagem das notificações')
      .withRequest('GET', '/api/v1/notifications', (request) => request.query({ limit: '50' }))
      .willRespondWith(200, (response) =>
        response.jsonBody({
          items: eachLike({
            id: uuid(NOTIFICATION_ID),
            kind: regex(/^(transfer_completed|transfer_rejected)$/, 'transfer_completed'),
            title: like('Transferência concluída'),
            message: like('Você transferiu R$ 150,00.'),
            transferId: uuid(TRANSFER_ID),
            createdAt: isoDateTime('2026-12-09T10:00:00.123456+00:00'),
            // Recém-chegada: ainda não lida
            readAt: null,
            isRead: boolean(false),
          }),
          unreadCount: integer(1),
        }),
      )
      .executeTest(async (server) => {
        const list = await firstValueFrom(api(server.url).list(50));
        expect(list.unreadCount).toBe(1);
      }));

  it('marca uma notificação como lida', () =>
    pact
      .addInteraction()
      .given(States.hasNotifications)
      .uponReceiving('a marcação de uma notificação como lida')
      .withRequest(
        'POST',
        fromProviderState(
          '/api/v1/notifications/${notificationId}/read',
          `/api/v1/notifications/${NOTIFICATION_ID}/read`,
        ),
      )
      .willRespondWith(204)
      .executeTest(async (server) => {
        await firstValueFrom(api(server.url).markRead(NOTIFICATION_ID), {
          defaultValue: undefined,
        });
      }));

  it('marca todas como lidas', () =>
    pact
      .addInteraction()
      .given(States.hasNotifications)
      .uponReceiving('a marcação de todas as notificações como lidas')
      .withRequest('POST', '/api/v1/notifications/read-all')
      .willRespondWith(204)
      .executeTest(async (server) => {
        await firstValueFrom(api(server.url).markAllRead(), { defaultValue: undefined });
      }));

  it('lista as filas de mensagens mortas (admin)', () =>
    pact
      .addInteraction()
      .given(States.admin)
      .uponReceiving('a listagem das DLQs')
      .withRequest('GET', '/api/v1/notifications/admin/dead-letters')
      .willRespondWith(200, (response) =>
        response.jsonBody(
          eachLike({
            queue: like(EMAIL_QUEUE),
            deadLetterQueue: like(`${EMAIL_QUEUE}.dlq`),
            messages: integer(0),
          }),
        ),
      )
      .executeTest(async (server) => {
        const queues = await firstValueFrom(api(server.url).deadLetters());
        expect(queues[0].queue).toBe(EMAIL_QUEUE);
      }));

  it('reprocessa uma DLQ (admin)', () =>
    pact
      .addInteraction()
      .given(States.admin)
      .uponReceiving('o reprocessamento de uma DLQ')
      // Nome de fila fixo: a API só aceita filas que existem na topologia (outra qualquer = 404)
      .withRequest('POST', `/api/v1/notifications/admin/dead-letters/${EMAIL_QUEUE}/replay`)
      .willRespondWith(200, (response) =>
        response.jsonBody({ queue: EMAIL_QUEUE, replayed: integer(0) }),
      )
      .executeTest(async (server) => {
        const result = await firstValueFrom(api(server.url).replay(EMAIL_QUEUE));
        expect(result.queue).toBe(EMAIL_QUEUE);
      }));
});
