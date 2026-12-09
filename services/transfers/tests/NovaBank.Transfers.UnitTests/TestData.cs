using NovaBank.Transfers.Application.Abstractions;
using NovaBank.Transfers.Domain.Transfers;

namespace NovaBank.Transfers.UnitTests;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    public static readonly Guid Source = Guid.Parse("0193b5a0-0000-7000-8000-000000000001");
    public static readonly Guid Destination = Guid.Parse("0193b5a0-0000-7000-8000-000000000002");

    public static Transfer NewTransfer(decimal amount = 150.75m, string requestedBy = "user-ana", string key = "chave-0001") =>
        Transfer.Request(Source, Destination, amount, requestedBy, "52998224725", key, Now).Value;
}

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>Dublê do usuário logado (no lugar das claims do token).</summary>
internal sealed record TestUser(string? UserId, string? Cpf, bool IsAdmin = false) : ICurrentUser
{
    public static readonly TestUser Ana = new("user-ana", "52998224725");
    public static readonly TestUser Bruno = new("user-bruno", "11144477735");
    public static readonly TestUser Admin = new("user-carla", "39053344705", IsAdmin: true);
}
