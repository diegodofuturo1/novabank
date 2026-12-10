import { expect, type Locator, type Page } from '@playwright/test';
import { addMoney, brl, moneyDigits, parseBrl } from '../support/money';

/** Agência + número: o que alguém precisa para transferir para esta conta. */
export interface AccountRef {
  readonly id: string;
  readonly branch: string;
  readonly number: string;
  /** Titular como está na conta (depende dos dados: quem abriu a conta pode ter digitado outro nome). */
  readonly holderName: string;
}

/** Detalhe da conta: saldo e o formulário de depósito/saque. */
export class AccountPage {
  static readonly url = /\/contas\/([0-9a-f-]{36})$/;

  private constructor(
    private readonly page: Page,
    readonly id: string,
  ) {}

  /** A página já aberta (depois de clicar no cartão ou de abrir a conta). */
  static async current(page: Page): Promise<AccountPage> {
    await expect(page).toHaveURL(AccountPage.url);
    const id = AccountPage.url.exec(new URL(page.url()).pathname)![1]!;
    const account = new AccountPage(page, id);
    await expect(account.balanceText).toBeVisible();
    return account;
  }

  private get balanceText(): Locator {
    return this.page.getByRole('region', { name: 'Saldo disponível' }).locator('.amount-xl');
  }

  async goto(): Promise<void> {
    await this.page.goto(`/contas/${this.id}`);
    await expect(this.balanceText).toBeVisible();
  }

  async balance(): Promise<number> {
    return parseBrl(await this.balanceText.innerText());
  }

  async expectBalance(value: number): Promise<void> {
    await expect(this.balanceText).toHaveText(brl(value));
  }

  /** Lê o cabeçalho: "Conta 00000002-7" e "Agência 0001 · Ana Souza · 529.982.247-25". */
  async ref(): Promise<AccountRef> {
    const title = await this.page.getByRole('heading', { level: 1 }).innerText();
    const subtitle = await this.page.locator('.page__subtitle').innerText();
    const [, branch, holderName] = /Agência\s+(\d{4})\s+·\s+(.+?)\s+·/.exec(subtitle)!;
    return {
      id: this.id,
      number: /Conta\s+(\S+)/.exec(title)![1]!,
      branch: branch!,
      holderName: holderName!,
    };
  }

  async deposit(amount: number): Promise<void> {
    const before = await this.balance();

    // O formulário é @defer (on idle): só aparece quando o navegador fica ocioso. O auto-wait cobre isso.
    await this.page.getByLabel('Depositar').check();
    await this.page.getByLabel('Valor (R$)').fill(moneyDigits(amount));
    await this.page.getByRole('button', { name: 'Confirmar depósito' }).click();

    await expect(
      this.page.getByRole('status').filter({ hasText: `Depósito de ${brl(amount)} realizado.` }),
    ).toBeVisible();
    await this.expectBalance(addMoney(before, amount));
  }
}
