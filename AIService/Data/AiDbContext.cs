using AIService.Entities;
using Microsoft.EntityFrameworkCore;

namespace AIService.Data;

public class AiDbContext : DbContext
{
    public AiDbContext(DbContextOptions<AiDbContext> options) : base(options) { }

    public DbSet<AiUsage> AiUsages => Set<AiUsage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AiUsage>(entity =>
        {
            entity.ToTable("ai_usages");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Feature).HasMaxLength(64).IsRequired();
            entity.Property(e => e.DeviceId).HasMaxLength(128);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");

            entity.HasIndex(e => e.UserId);
            entity.HasIndex(e => e.DeviceId);
            entity.HasIndex(e => e.CreatedAt);
        });
    }
}
