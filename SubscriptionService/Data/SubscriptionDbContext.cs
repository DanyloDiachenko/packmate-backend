using Microsoft.EntityFrameworkCore;
using SubscriptionService.Entities;

namespace SubscriptionService.Data;

public class SubscriptionDbContext : DbContext
{
    public SubscriptionDbContext(DbContextOptions<SubscriptionDbContext> options) : base(options) { }

    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<AppleTransaction> AppleTransactions => Set<AppleTransaction>();
    public DbSet<AppleNotificationEvent> AppleNotificationEvents => Set<AppleNotificationEvent>();
    public DbSet<UserEntitlement> UserEntitlements => Set<UserEntitlement>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Subscription>(e =>
        {
            e.ToTable("subscriptions");
            e.HasKey(s => s.Id);
            e.HasIndex(s => s.UserId);
            e.HasIndex(s => s.OriginalTransactionId).IsUnique();
        });

        modelBuilder.Entity<AppleTransaction>(e =>
        {
            e.ToTable("apple_transactions");
            e.HasKey(t => t.Id);
            e.HasIndex(t => t.TransactionId).IsUnique();
            e.HasIndex(t => t.OriginalTransactionId);
        });

        modelBuilder.Entity<AppleNotificationEvent>(e =>
        {
            e.ToTable("apple_notification_events");
            e.HasKey(n => n.Id);
            e.HasIndex(n => n.NotificationUuid).IsUnique();
            e.HasIndex(n => n.OriginalTransactionId);
        });

        modelBuilder.Entity<UserEntitlement>(e =>
        {
            e.ToTable("user_entitlements");
            e.HasKey(ue => ue.Id);
            e.HasIndex(ue => new { ue.UserId, ue.Entitlement }).IsUnique();
        });
    }
}
