using Microsoft.EntityFrameworkCore;
using NovaBank.Transfers.Infrastructure.Persistence;

namespace NovaBank.Transfers.Api.Extensions;

public static class MigrationExtensions
{
    /// <summary>
    /// Aplica migrations pendentes na subida. Prático em dev/testes; em produção o ideal é aplicar
    /// num passo separado do pipeline de deploy (Fase 6/7), para não depender de várias réplicas competindo.
    /// </summary>
    public static async Task ApplyMigrationsAsync(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TransfersDbContext>();
        await db.Database.MigrateAsync();
    }
}
