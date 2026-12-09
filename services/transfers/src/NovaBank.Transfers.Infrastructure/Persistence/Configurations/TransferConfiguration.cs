using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NovaBank.Transfers.Domain.Transfers;

namespace NovaBank.Transfers.Infrastructure.Persistence.Configurations;

internal sealed class TransferConfiguration : IEntityTypeConfiguration<Transfer>
{
    public void Configure(EntityTypeBuilder<Transfer> builder)
    {
        builder.ToTable("transfers");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.Amount).HasPrecision(18, 2);
        builder.Property(t => t.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.RequestedBy).HasMaxLength(64);
        builder.Property(t => t.RequesterCpf).HasMaxLength(11).IsFixedLength();
        builder.Property(t => t.IdempotencyKey).HasMaxLength(Transfer.IdempotencyKeyMaxLength);
        builder.Property(t => t.RejectionStage).HasMaxLength(20);
        builder.Property(t => t.RejectionCode).HasMaxLength(100);
        builder.Property(t => t.RejectionReason).HasMaxLength(300);

        // Garantia FINAL de idempotência: mesmo se o Redis perder a chave, o banco recusa a duplicata
        builder.HasIndex(t => new { t.RequestedBy, t.IdempotencyKey }).IsUnique();

        // Consultas futuras: transferências de uma conta (extrato, antifraude)
        builder.HasIndex(t => t.SourceAccountId);

        // Concorrência otimista: os consumidores da saga mudam o status
        builder.Property<uint>("xmin").IsRowVersion();

        builder.Ignore(t => t.DomainEvents);
    }
}
