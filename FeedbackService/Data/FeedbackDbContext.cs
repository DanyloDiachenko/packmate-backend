using FeedbackService.Entities;
using Microsoft.EntityFrameworkCore;

namespace FeedbackService.Data;

public class FeedbackDbContext : DbContext
{
    public FeedbackDbContext(DbContextOptions<FeedbackDbContext> options) : base(options) { }

    public DbSet<IssueReport> IssueReports => Set<IssueReport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<IssueReport>(entity =>
        {
            entity.ToTable("issue_reports");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.UserId);
            entity.Property(e => e.Email).HasMaxLength(256);
            entity.Property(e => e.Message).IsRequired();
            entity.Property(e => e.Category).HasMaxLength(32);
            entity.Property(e => e.AppVersion).HasMaxLength(32);
            entity.Property(e => e.Rating);
            entity.Property(e => e.Status).HasMaxLength(16).HasDefaultValue(IssueStatus.Open).IsRequired();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");

            entity.HasIndex(e => e.UserId);
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.CreatedAt);
        });
    }
}
