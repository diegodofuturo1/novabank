using Microsoft.EntityFrameworkCore;
using NovaBank.Notifications.Api.Domain;

namespace NovaBank.Notifications.Api.Persistence;

public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<UserContact> UserContacts => Set<UserContact>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Notification>(entity =>
        {
            entity.ToTable("notifications");
            entity.HasKey(n => n.Id);
            entity.Property(n => n.Id).ValueGeneratedNever();
            entity.Property(n => n.UserId).HasMaxLength(64).IsRequired();
            entity.Property(n => n.Kind).HasMaxLength(50).IsRequired();
            entity.Property(n => n.Title).HasMaxLength(Notification.TitleMaxLength).IsRequired();
            entity.Property(n => n.Message).HasMaxLength(Notification.MessageMaxLength).IsRequired();
            entity.Ignore(n => n.IsRead);

            // A central lista as notificações do usuário, das mais novas para as mais antigas
            entity.HasIndex(n => new { n.UserId, n.CreatedAt }).IsDescending(false, true);
        });

        modelBuilder.Entity<UserContact>(entity =>
        {
            entity.ToTable("user_contacts");
            entity.HasKey(c => c.UserId);
            entity.Property(c => c.UserId).HasMaxLength(64);
            entity.Property(c => c.Email).HasMaxLength(254).IsRequired();
            entity.Property(c => c.Name).HasMaxLength(200);
        });
    }
}
