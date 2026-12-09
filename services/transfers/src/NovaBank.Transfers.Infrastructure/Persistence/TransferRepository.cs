using Microsoft.EntityFrameworkCore;
using NovaBank.Transfers.Application.Abstractions;
using NovaBank.Transfers.Domain.Transfers;

namespace NovaBank.Transfers.Infrastructure.Persistence;

internal sealed class TransferRepository(TransfersDbContext db) : ITransferRepository
{
    public Task<Transfer?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Transfers.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<Transfer?> FindByIdempotencyKeyAsync(string requestedBy, string idempotencyKey, CancellationToken cancellationToken) =>
        db.Transfers.FirstOrDefaultAsync(t => t.RequestedBy == requestedBy && t.IdempotencyKey == idempotencyKey, cancellationToken);

    public void Add(Transfer transfer) => db.Transfers.Add(transfer);
}
