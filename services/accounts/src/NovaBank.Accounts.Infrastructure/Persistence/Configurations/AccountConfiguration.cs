using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NovaBank.Accounts.Domain.Accounts;

namespace NovaBank.Accounts.Infrastructure.Persistence.Configurations;

/// <summary>
/// Mapeamento do agregado para a tabela. Fica na Infrastructure para o domínio não conhecer o EF Core
/// (por isso não usamos atributos como [Key] nas classes de domínio).
/// </summary>
internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("accounts");

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever(); // Guid v7 gerado pelo domínio

        // Value Objects de um valor só → value converter (vira uma coluna simples)
        builder.Property(a => a.Number)
            .HasConversion(n => n.Value, v => AccountNumber.FromTrusted(v))
            .HasMaxLength(10)
            .IsRequired();
        builder.HasIndex(a => a.Number).IsUnique();

        builder.Property(a => a.HolderCpf)
            .HasConversion(c => c.Value, v => Cpf.FromTrusted(v))
            .HasMaxLength(11)
            .IsFixedLength()
            .IsRequired();
        builder.HasIndex(a => a.HolderCpf).IsUnique(); // garantia final contra CPF duplicado (corrida entre requisições)

        builder.Property(a => a.HolderName).HasMaxLength(AccountErrors.HolderNameMaxLength).IsRequired();
        builder.Property(a => a.Branch).HasMaxLength(4).IsRequired();
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.OpenedAt).IsRequired();

        // Value Object com vários campos → complex type (colunas balance_amount e balance_currency na mesma tabela)
        builder.ComplexProperty(a => a.Balance, money =>
        {
            money.Property(m => m.Amount).HasColumnName("balance_amount").HasPrecision(18, 2);
            money.Property(m => m.Currency).HasColumnName("balance_currency").HasMaxLength(3).IsFixedLength();
        });

        // Concorrência otimista: no PostgreSQL, uint + IsRowVersion mapeia para a coluna de sistema xmin,
        // que muda a cada UPDATE. Se outro processo alterou a linha, o SaveChanges lança DbUpdateConcurrencyException.
        builder.Property<uint>("Version").IsRowVersion();

        builder.Ignore(a => a.DomainEvents);
    }
}
