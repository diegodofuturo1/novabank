import { provideRouter } from '@angular/router';
import { render, screen } from '@testing-library/angular';
import userEvent from '@testing-library/user-event';
import { of } from 'rxjs';
import { NotificationsApi } from '../../core/api/notifications-api';
import { NotificationService } from '../../core/notifications/notification.service';
import DeadLettersPage from './dead-letters.page';

async function setup() {
  const api = {
    deadLetters: vi
      .fn()
      .mockReturnValueOnce(
        of([
          { queue: 'notifications.email', deadLetterQueue: 'notifications.email.dlq', messages: 3 },
          { queue: 'notifications.push', deadLetterQueue: 'notifications.push.dlq', messages: 0 },
        ]),
      )
      .mockReturnValue(
        of([
          { queue: 'notifications.email', deadLetterQueue: 'notifications.email.dlq', messages: 0 },
          { queue: 'notifications.push', deadLetterQueue: 'notifications.push.dlq', messages: 0 },
        ]),
      ),
    replay: vi.fn(() => of({ queue: 'notifications.email', replayed: 3 })),
  };
  const toasts = { success: vi.fn(), error: vi.fn() };
  await render(DeadLettersPage, {
    providers: [
      provideRouter([]),
      { provide: NotificationsApi, useValue: api },
      { provide: NotificationService, useValue: toasts },
    ],
  });
  return { api, toasts, user: userEvent.setup() };
}

describe('DeadLettersPage', () => {
  it('mostra quantas mensagens estão paradas em cada DLQ', async () => {
    await setup();

    const email = await screen.findByRole('row', { name: /E-mail/ });
    expect(email.textContent).toContain('3');
    // Fila sem mensagens não oferece reprocessar
    expect(screen.getAllByRole('button', { name: 'Reprocessar' })).toHaveLength(1);
  });

  it('reprocessar pede confirmação (2 cliques) e atualiza a contagem', async () => {
    const { api, toasts, user } = await setup();

    await user.click(await screen.findByRole('button', { name: 'Reprocessar' }));
    expect(api.replay).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Confirmar: reprocessar 3' }));

    expect(api.replay).toHaveBeenCalledWith('notifications.email');
    expect(toasts.success).toHaveBeenCalledWith(
      '3 mensagem(ns) de E-mail devolvida(s) para a fila.',
    );
    expect(await screen.findByText('Nenhuma mensagem parada. Tudo em dia.')).toBeTruthy();
  });
});
