using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NovaBank.Accounts.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Carga inicial do extrato (Fase 4.3). Contas abertas ANTES desta versão nunca publicaram eventos,
    /// então o read model do Statement não as conheceria. Esta migration coloca no outbox, para cada conta:
    /// <list type="bullet">
    ///   <item><c>accounts.opened</c> (com a data real de abertura);</item>
    ///   <item><c>accounts.entry_posted</c> do tipo <c>opening_balance</c> com o saldo atual (se maior que zero),
    ///   porque o histórico de depósitos antigos não foi guardado em lugar nenhum.</item>
    /// </list>
    /// Os ids são derivados do id da conta (md5 → uuid): se a carga rodar de novo, o Statement reconhece as
    /// cópias e não duplica nada. O publisher do outbox envia normalmente, como qualquer outro evento.
    /// </summary>
    public partial class AccountLedgerBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO outbox_messages (id, topic, key, type, payload, correlation_id, occurred_at, attempts)
                SELECT md5('accounts.opened:' || a.id)::uuid,
                       'accounts.events',
                       a.id::text,
                       'accounts.opened',
                       jsonb_build_object(
                           'id', md5('accounts.opened:' || a.id)::uuid,
                           'type', 'accounts.opened',
                           'version', 1,
                           'occurredAt', a.opened_at,
                           'correlationId', 'backfill-4-3',
                           'data', jsonb_build_object(
                               'accountId', a.id,
                               'branch', a.branch,
                               'number', a.number,
                               'holderName', a.holder_name,
                               'holderCpf', a.holder_cpf,
                               'currency', a.balance_currency,
                               'openedAt', a.opened_at)),
                       'backfill-4-3',
                       a.opened_at,
                       0
                FROM accounts a;

                INSERT INTO outbox_messages (id, topic, key, type, payload, correlation_id, occurred_at, attempts)
                SELECT md5('accounts.opening_balance:' || a.id)::uuid,
                       'accounts.events',
                       a.id::text,
                       'accounts.entry_posted',
                       jsonb_build_object(
                           'id', md5('accounts.opening_balance:' || a.id)::uuid,
                           'type', 'accounts.entry_posted',
                           'version', 1,
                           'occurredAt', now(),
                           'correlationId', 'backfill-4-3',
                           'data', jsonb_build_object(
                               'accountId', a.id,
                               'kind', 'opening_balance',
                               'amount', a.balance_amount,
                               'balanceAfter', a.balance_amount,
                               'currency', a.balance_currency,
                               'transferId', null,
                               'counterpartAccountId', null,
                               'counterpartAccountNumber', null,
                               'postedAt', now())),
                       'backfill-4-3',
                       now(),
                       0
                FROM accounts a
                WHERE a.balance_amount > 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Só remove o que ainda não foi publicado: o que já foi para o Kafka não tem como "despublicar"
            migrationBuilder.Sql("DELETE FROM outbox_messages WHERE correlation_id = 'backfill-4-3' AND processed_at IS NULL;");
        }
    }
}
