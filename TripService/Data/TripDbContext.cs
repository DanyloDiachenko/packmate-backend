using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TripService.DTOs;
using TripService.Entities;

namespace TripService.Data;

public class TripDbContext : DbContext
{
    public TripDbContext(DbContextOptions<TripDbContext> options) : base(options) { }

    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<TripWeatherForecastCache> TripWeatherForecasts => Set<TripWeatherForecastCache>();
    public DbSet<TripWeatherImpact> TripWeatherImpacts => Set<TripWeatherImpact>();
    public DbSet<TripLuggage> TripLuggages => Set<TripLuggage>();
    public DbSet<TripStop> TripStops => Set<TripStop>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Trip>(entity =>
        {
            entity.ToTable("trips");
            entity.HasKey(t => t.Id);

            entity.Property(t => t.Id).IsRequired();
            entity.HasIndex(t => t.UserId);

            entity.Property(t => t.Tags).IsRequired();
            entity.Property(t => t.DepartDate).IsRequired();
            entity.Property(t => t.ReturnDate).IsRequired();
            entity.Property(t => t.IsArchived).HasDefaultValue(false);
            entity.Property(t => t.HasWeatherImpact).HasDefaultValue(false);
            entity.Property(t => t.LastWeatherCheckAt);
            entity.Property(t => t.HasLuggageConfig).HasDefaultValue(false);
            entity.Property(t => t.TripType).HasMaxLength(16).HasDefaultValue(TripTypes.Single).IsRequired();
            entity.Property(t => t.Name).HasMaxLength(100);

            entity.OwnsOne(t => t.Destination, destBuilder =>
            {
                destBuilder.ToJson();
            });

            entity.Property(t => t.CreatedAt).HasDefaultValueSql("NOW()");
        });

        modelBuilder.Entity<TripWeatherForecastCache>(entity =>
        {
            entity.ToTable("trip_weather_forecasts");
            entity.HasKey(f => f.Id);
            entity.Property(f => f.TripId).IsRequired();
            entity.Property(f => f.ForecastDate).IsRequired();
            entity.Property(f => f.Condition).HasMaxLength(64).IsRequired();
            entity.Property(f => f.IconName).HasMaxLength(64).IsRequired();
            entity.Property(f => f.RainProbability).HasDefaultValue(0);
            entity.Property(f => f.UvIndex).HasDefaultValue(0);
            entity.Property(f => f.WindSpeed).HasDefaultValue(0);
            entity.Property(f => f.FetchedAt).HasDefaultValueSql("NOW()");

            entity.HasIndex(f => new { f.TripId, f.ForecastDate }).IsUnique();

            entity.HasOne(f => f.Trip)
                .WithMany()
                .HasForeignKey(f => f.TripId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TripWeatherImpact>(entity =>
        {
            entity.ToTable("trip_weather_impacts");
            entity.HasKey(i => i.Id);
            entity.Property(i => i.TripId).IsRequired();
            entity.Property(i => i.DetectedAt).HasDefaultValueSql("NOW()");
            entity.Property(i => i.IsResolved).HasDefaultValue(false);

            entity.Property(i => i.Highlights)
                .HasColumnType("jsonb")
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<List<WeatherHighlightDto>>(v, (JsonSerializerOptions?)null) ?? new List<WeatherHighlightDto>()
                );

            entity.Property(i => i.Proposals)
                .HasColumnType("jsonb")
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<List<WeatherProposalDto>>(v, (JsonSerializerOptions?)null) ?? new List<WeatherProposalDto>()
                );

            entity.HasIndex(i => i.TripId);

            entity.HasOne(i => i.Trip)
                .WithMany()
                .HasForeignKey(i => i.TripId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<TripStop>(entity =>
        {
            entity.ToTable("trip_stops");
            entity.HasKey(s => s.Id);

            entity.Property(s => s.TripId).IsRequired();
            entity.Property(s => s.Position).IsRequired();
            entity.Property(s => s.ArrivalDate).IsRequired();
            entity.Property(s => s.DepartureDate).IsRequired();
            entity.Property(s => s.HasWeatherImpact).HasDefaultValue(false);
            entity.Property(s => s.WeatherToday).HasMaxLength(64);
            entity.Property(s => s.CurrentSeason).HasMaxLength(32);
            entity.Property(s => s.CreatedAt).HasDefaultValueSql("NOW()");
            entity.Property(s => s.UpdatedAt).HasDefaultValueSql("NOW()");

            entity.OwnsOne(s => s.Destination, d => d.ToJson());

            entity.Property(s => s.Tags).HasColumnType("jsonb")
                .HasConversion(
                    v => System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                    v => System.Text.Json.JsonSerializer.Deserialize<List<string>>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<string>()
                );

            entity.HasIndex(s => new { s.TripId, s.Position }).IsUnique();

            entity.HasOne(s => s.Trip)
                .WithMany(t => t.Stops)
                .HasForeignKey(s => s.TripId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TripLuggage>(entity =>
        {
            entity.ToTable("trip_luggage");
            entity.HasKey(l => l.Id);

            entity.Property(l => l.TripId).IsRequired();
            entity.Property(l => l.Type).HasMaxLength(32).IsRequired();
            entity.Property(l => l.Name).HasMaxLength(100).IsRequired();
            entity.Property(l => l.SortOrder).HasDefaultValue(0);
            entity.Property(l => l.CreatedAt).HasDefaultValueSql("NOW()");

            entity.HasIndex(l => l.TripId);

            entity.HasOne(l => l.Trip)
                .WithMany()
                .HasForeignKey(l => l.TripId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}