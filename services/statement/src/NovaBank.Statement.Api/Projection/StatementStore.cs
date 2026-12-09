using Microsoft.Extensions.Diagnostics.HealthChecks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using NovaBank.Statement.Api.Queries;

namespace NovaBank.Statement.Api.Projection;

/// <summary>Acesso ao MongoDB do extrato: gravação (pela projeção) e leitura (pela API).</summary>
public sealed class StatementStore(IMongoDatabase database)
{
    public const string AccountsCollection = "accounts";
    public const string EntriesCollection = "entries";

    private IMongoCollection<AccountView> Accounts => database.GetCollection<AccountView>(AccountsCollection);

    private IMongoCollection<EntryView> Entries => database.GetCollection<EntryView>(EntriesCollection);

    /// <summary>Insere ou substitui: aplicar o mesmo "conta aberta" duas vezes dá o mesmo resultado (idempotente).</summary>
    public Task UpsertAccountAsync(AccountView account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        return Accounts.ReplaceOneAsync(a => a.Id == account.Id, account, new ReplaceOptions { IsUpsert = true }, cancellationToken);
    }

    /// <summary>Grava o lançamento. Devolve false se ele já existia (mensagem repetida): nada muda.</summary>
    public async Task<bool> TryInsertEntryAsync(EntryView entry, CancellationToken cancellationToken)
    {
        try
        {
            await Entries.InsertOneAsync(entry, cancellationToken: cancellationToken);
            return true;
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public async Task<AccountView?> FindAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        await Accounts.Find(a => a.Id == accountId).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Lançamento mais recente: o saldo atual da conta é o "saldo depois" dele.</summary>
    public async Task<EntryView?> LatestEntryAsync(Guid accountId, CancellationToken cancellationToken) =>
        await Entries.Find(e => e.AccountId == accountId)
            .SortByDescending(e => e.PostedAt).ThenByDescending(e => e.Id)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Uma página do extrato, do mais recente para o mais antigo.
    ///
    /// Paginação por CURSOR (keyset), não por número de página (skip/offset):
    /// <list type="bullet">
    ///   <item>skip(10000) obriga o banco a percorrer e descartar 10 mil documentos; o cursor vai direto ao
    ///   ponto pelo índice, então a página 500 custa o mesmo que a página 1;</item>
    ///   <item>se um lançamento novo chega enquanto o cliente rola a tela, o offset "empurra" tudo e a mesma
    ///   linha aparece duas vezes; o cursor ("depois DESTE lançamento") não sofre com isso.</item>
    /// </list>
    /// O desempate por _id garante uma ordem total mesmo com dois lançamentos no mesmo instante.
    /// </summary>
    public async Task<List<EntryView>> QueryEntriesAsync(EntryFilter filter, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var f = Builders<EntryView>.Filter;
        var conditions = new List<FilterDefinition<EntryView>> { f.Eq(e => e.AccountId, filter.AccountId) };

        if (filter.From is { } from)
        {
            conditions.Add(f.Gte(e => e.PostedAt, from));
        }

        if (filter.To is { } to)
        {
            conditions.Add(f.Lt(e => e.PostedAt, to));
        }

        if (filter.Direction is { } direction)
        {
            conditions.Add(f.Eq(e => e.Direction, direction));
        }

        if (filter.Kind is { } kind)
        {
            conditions.Add(f.Eq(e => e.Kind, kind));
        }

        if (filter.After is { } cursor)
        {
            // "Mais antigo que o último item da página anterior"
            conditions.Add(f.Or(
                f.Lt(e => e.PostedAt, cursor.PostedAt),
                f.And(f.Eq(e => e.PostedAt, cursor.PostedAt), f.Lt(e => e.Id, cursor.Id))));
        }

        return await Entries.Find(f.And(conditions))
            .SortByDescending(e => e.PostedAt).ThenByDescending(e => e.Id)
            .Limit(limit)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Índice composto na MESMA ordem da consulta: o Mongo encontra a conta e já lê os lançamentos ordenados,
    /// sem ordenar em memória. Criar um índice que já existe não faz nada (pode rodar a cada subida).
    /// </summary>
    public async Task EnsureIndexesAsync(CancellationToken cancellationToken)
    {
        var keys = Builders<EntryView>.IndexKeys
            .Ascending(e => e.AccountId)
            .Descending(e => e.PostedAt)
            .Descending(e => e.Id);
        await Entries.Indexes.CreateOneAsync(
            new CreateIndexModel<EntryView>(keys, new CreateIndexOptions { Name = "ix_entries_account_posted" }),
            cancellationToken: cancellationToken);
    }

    public Task PingAsync(CancellationToken cancellationToken) =>
        database.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1), cancellationToken: cancellationToken);
}

/// <summary>Filtros já validados de uma consulta ao extrato.</summary>
public sealed record EntryFilter(Guid AccountId, DateTime? From, DateTime? To, string? Direction, string? Kind, StatementCursor? After);

/// <summary>Configuração do Mongo e mapeamentos BSON (globais no driver: registrados uma vez por processo).</summary>
public static class StatementMongo
{
    public const string ConnectionStringName = "StatementDb";
    public const string DefaultDatabase = "statement";

    private static int _registered;

    public static IServiceCollection AddStatementMongo(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException($"Connection string '{ConnectionStringName}' não configurada.");
        }

        RegisterMappings();

        var url = MongoUrl.Create(connectionString);
        // MongoClient é thread-safe e guarda o pool de conexões: um por aplicação (singleton)
        services.AddSingleton<IMongoClient>(_ => new MongoClient(url));
        services.AddSingleton(sp => sp.GetRequiredService<IMongoClient>().GetDatabase(url.DatabaseName ?? DefaultDatabase));
        services.AddSingleton<StatementStore>();
        services.AddHostedService<StatementIndexesInitializer>();
        return services;
    }

    private static void RegisterMappings()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1)
        {
            return;
        }

        // Guid no formato padrão (UUID, subtipo 4). Sem isto o driver 3 recusa gravar Guid.
        BsonSerializer.TryRegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));

        // Campos em camelCase no Mongo; campos extras (de versões futuras) são ignorados na leitura
        ConventionRegistry.Register(
            "novabank-statement",
            new ConventionPack { new CamelCaseElementNameConvention(), new IgnoreExtraElementsConvention(true) },
            type => type.Namespace?.StartsWith("NovaBank.Statement", StringComparison.Ordinal) == true);
    }
}

/// <summary>Cria os índices na subida do serviço.</summary>
internal sealed class StatementIndexesInitializer(StatementStore store) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => store.EnsureIndexesAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Readiness: o Mongo responde?</summary>
internal sealed class MongoHealthCheck(StatementStore store) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await store.PingAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is MongoException or TimeoutException)
        {
            return HealthCheckResult.Unhealthy("MongoDB indisponível.", ex);
        }
    }
}
