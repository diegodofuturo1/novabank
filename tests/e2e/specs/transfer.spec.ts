import { DashboardPage } from '../pages/dashboard.page';
import { NotificationsPage } from '../pages/notifications.page';
import { StatementPage } from '../pages/statement.page';
import { TransferPage } from '../pages/transfer.page';
import { expect, test } from '../support/fixtures';
import { addMoney, uniqueAmount } from '../support/money';
import { users } from '../support/users';

/**
 * A jornada principal do banco, de ponta a ponta: navegador → gateway → Accounts / Transfers → Kafka →
 * antifraude → Accounts → Statement (MongoDB) e Notifications (RabbitMQ + SignalR).
 * Os passos (test.step) aparecem no relatório e no trace: quando falha, você sabe em QUAL passo.
 */
test.describe('Transferência entre clientes', () => {
  test('é concluída, aparece no extrato dos dois lados e gera notificação', async ({ loginAs }) => {
    const ana = await loginAs(users.ana);
    const bruno = await loginAs(users.bruno);

    // Valor com centavos aleatórios: identifica os lançamentos desta execução
    const amount = uniqueAmount(10, 100);

    const brunoAccount = await new DashboardPage(bruno).openAccount();
    const brunoRef = await brunoAccount.ref();
    const brunoBalance = await brunoAccount.balance();

    const anaAccount = await new DashboardPage(ana).openAccount();
    const anaRef = await anaAccount.ref();

    await test.step('Ana deposita o valor (operação síncrona: o saldo muda na hora)', async () => {
      await anaAccount.deposit(amount);
    });
    const anaBalance = await anaAccount.balance();

    await test.step('Ana transfere para o Bruno e acompanha a saga até concluir', async () => {
      const transfer = new TransferPage(ana);
      await transfer.send(brunoRef, amount);
      await transfer.expectResult('Completed');
      await expect(transfer.result).toContainText('Transferência concluída');
    });

    await test.step('O saldo dos dois muda', async () => {
      await anaAccount.goto();
      await anaAccount.expectBalance(addMoney(anaBalance, -amount));
      await brunoAccount.goto();
      await brunoAccount.expectBalance(addMoney(brunoBalance, amount));
    });

    await test.step('O extrato (read model) mostra a saída para a Ana e a entrada para o Bruno', async () => {
      await new StatementPage(ana).expectEntry(
        anaRef.id,
        'debit',
        `Transferência enviada para a conta ${brunoRef.number}`,
        amount,
      );
      await new StatementPage(bruno).expectEntry(
        brunoRef.id,
        'credit',
        `Transferência recebida da conta ${anaRef.number}`,
        amount,
      );
    });

    await test.step('A Ana recebe a notificação de transferência concluída', async () => {
      await new NotificationsPage(ana).expectNotification('Transferência concluída', amount);
    });
  });

  test('acima do limite é recusada pelo antifraude e nenhum valor sai da conta', async ({
    loginAs,
  }) => {
    const bruno = await loginAs(users.bruno);
    const ana = await loginAs(users.ana);

    // Limite por transferência: R$ 5.000,00 (MaxAmountRule, a primeira regra do motor antifraude)
    const amount = uniqueAmount(5000.01, 5100);

    const anaRef = await (await new DashboardPage(ana).openAccount()).ref();
    const brunoAccount = await new DashboardPage(bruno).openAccount();

    await test.step('Bruno deposita o suficiente (o front bloqueia valor acima do saldo antes de enviar)', async () => {
      await brunoAccount.deposit(amount);
    });
    const balance = await brunoAccount.balance();

    await test.step('Bruno tenta transferir e a saga termina em recusa, com o motivo', async () => {
      const transfer = new TransferPage(bruno);
      await transfer.send(anaRef, amount);
      await transfer.expectResult('Rejected');
      await expect(transfer.result).toContainText(
        'O valor ultrapassa o limite de R$ 5.000,00 por transferência.',
      );
      await expect(transfer.result).toContainText('Nenhum valor saiu da sua conta.');
    });

    await test.step('O saldo continua o mesmo', async () => {
      await brunoAccount.goto();
      await brunoAccount.expectBalance(balance);
    });

    await test.step('O Bruno é avisado da recusa', async () => {
      await new NotificationsPage(bruno).expectNotification('Transferência recusada', amount);
    });
  });
});
