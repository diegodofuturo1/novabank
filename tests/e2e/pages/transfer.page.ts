import { expect, type Locator, type Page } from '@playwright/test';
import { brl, moneyDigits } from '../support/money';
import type { AccountRef } from './account.page';

export type TransferStatus = 'Completed' | 'Rejected';

/** Mesma regra da Accounts API (FindRecipient.MaskName): "Ana Maria Souza" → "Ana M. S." */
function maskName(fullName: string): string {
  const [first, ...rest] = fullName.trim().split(/\s+/);
  return [first, ...rest.map((part) => `${part[0]!.toUpperCase()}.`)].join(' ');
}

/** Assistente de transferência: destinatário → valor → revisão → resultado (acompanhado ao vivo). */
export class TransferPage {
  constructor(private readonly page: Page) {}

  /** O resultado: role=status com data-status, que muda de "Requested" para o desfecho da saga. */
  get result(): Locator {
    return this.page.locator('[role="status"][data-status]');
  }

  async send(to: AccountRef, amount: number): Promise<void> {
    await this.page.goto('/transferir');

    // 1. Para quem
    await this.page.getByLabel('Agência').fill(to.branch);
    await this.page.getByLabel('Conta', { exact: true }).fill(to.number);
    await this.page.getByRole('button', { name: 'Continuar' }).click();

    // 2. Quanto: a busca confirma o destinatário antes de pedir o valor. O nome vem MASCARADO ("Ana S."):
    // quem transfere confere a pessoa sem ver o nome completo de um terceiro (privacidade / LGPD)
    await expect(this.page.getByText(`Para ${maskName(to.holderName)}`)).toBeVisible();
    await this.page.getByLabel('Valor (R$)').fill(moneyDigits(amount));
    await this.page.getByRole('button', { name: 'Revisar' }).click();

    // 3. Revisão
    await expect(
      this.page.getByRole('heading', { name: 'Confira antes de confirmar' }),
    ).toBeVisible();
    await expect(this.page.getByRole('definition').filter({ hasText: brl(amount) })).toBeVisible();
    await this.page.getByRole('button', { name: 'Confirmar transferência' }).click();
  }

  /**
   * Espera a saga terminar: Transfers → Kafka → antifraude → Accounts (débito/crédito) → Transfers.
   * A tela fica em "Processando…" até o push do SignalR (ou o polling de segurança) trazer o desfecho.
   */
  async expectResult(status: TransferStatus): Promise<void> {
    await expect(this.result).toHaveAttribute('data-status', status, { timeout: 60_000 });
  }
}
