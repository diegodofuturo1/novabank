import { expect, type Page } from '@playwright/test';
import { brlPattern } from '../support/money';

/** Central de notificações: RabbitMQ → Notifications API → lista (e push ao vivo pelo SignalR). */
export class NotificationsPage {
  constructor(private readonly page: Page) {}

  async expectNotification(title: string, amount: number): Promise<void> {
    const item = this.page
      .getByRole('list', { name: 'Notificações' })
      .getByRole('listitem')
      .filter({ hasText: title })
      .filter({ hasText: brlPattern(amount) });

    // Também é assíncrona (Kafka → comando no RabbitMQ → banco): mesma espera do extrato
    await expect(async () => {
      await this.page.goto('/notificacoes');
      await expect(item).toBeVisible({ timeout: 3_000 });
    }).toPass({ timeout: 30_000 });
  }
}
