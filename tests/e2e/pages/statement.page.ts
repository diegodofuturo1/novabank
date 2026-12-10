import { expect, type Locator, type Page } from '@playwright/test';
import { brlPattern } from '../support/money';

export type Direction = 'credit' | 'debit';

/** Extrato: o read model (CQRS) que a Statement API projeta no MongoDB a partir dos eventos do Kafka. */
export class StatementPage {
  constructor(private readonly page: Page) {}

  async goto(accountId: string): Promise<void> {
    await this.page.goto(`/contas/${accountId}/extrato`);
  }

  entry(direction: Direction, description: string, amount: number): Locator {
    return this.page
      .locator(`[role="listitem"][data-direction="${direction}"]`)
      .filter({ hasText: description })
      .filter({ hasText: brlPattern(amount) });
  }

  /**
   * O extrato é EVENTUALMENTE consistente: o lançamento chega pelo Kafka um pouco depois da operação.
   * toPass repete o bloco (recarregando a página) até passar ou estourar o prazo: é o jeito certo de esperar
   * consistência eventual, em vez de um sleep fixo que ou sobra ou falta.
   */
  async expectEntry(
    accountId: string,
    direction: Direction,
    description: string,
    amount: number,
  ): Promise<void> {
    await expect(async () => {
      await this.goto(accountId);
      await expect(this.entry(direction, description, amount)).toBeVisible({ timeout: 3_000 });
    }).toPass({ timeout: 30_000 });
  }
}
