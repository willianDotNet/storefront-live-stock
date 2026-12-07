using Microsoft.EntityFrameworkCore;
using StockApi.Domain;

namespace StockApi.Infrastructure;

public class StockDbContext : DbContext
{
    public StockDbContext(DbContextOptions<StockDbContext> options) : base(options)
    {
    }

    public DbSet<Store> Stores => Set<Store>();
    public DbSet<ProductStock> ProductStocks => Set<ProductStock>();
    public DbSet<StockReservation> Reservations => Set<StockReservation>();
    public DbSet<StockEvent> StockEvents => Set<StockEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Store>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.HasIndex(s => s.Code).IsUnique();
            entity.Property(s => s.Code).HasMaxLength(64).IsRequired();
            entity.Property(s => s.Name).HasMaxLength(160).IsRequired();
            entity.Property(s => s.City).HasMaxLength(120).IsRequired();
        });

        modelBuilder.Entity<ProductStock>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.HasIndex(p => new { p.StoreCode, p.Sku }).IsUnique();
            entity.Property(p => p.Sku).HasMaxLength(64).IsRequired();
            entity.Property(p => p.ProductName).HasMaxLength(200).IsRequired();
            entity.Property(p => p.Category).HasMaxLength(100).IsRequired();
            entity.Property(p => p.StoreCode).HasMaxLength(64).IsRequired();
            entity.Property(p => p.StoreName).HasMaxLength(160).IsRequired();
            entity.Property(p => p.Price).HasPrecision(12, 2);
            entity.Property(p => p.Version).IsConcurrencyToken();
            entity.Ignore(p => p.AvailableQuantity);
        });

        modelBuilder.Entity<StockReservation>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.HasIndex(r => new { r.Status, r.ExpiresAt });
            entity.Property(r => r.Sku).HasMaxLength(64).IsRequired();
            entity.Property(r => r.StoreCode).HasMaxLength(64).IsRequired();
            entity.Property(r => r.CustomerSessionId).HasMaxLength(128).IsRequired();
        });

        modelBuilder.Entity<StockEvent>(entity =>
        {
            entity.HasKey(e => e.Sequence);
            entity.Property(e => e.Sequence).ValueGeneratedNever();
            entity.Property(e => e.Sku).HasMaxLength(64).IsRequired();
            entity.Property(e => e.ProductName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.StoreCode).HasMaxLength(64).IsRequired();
            entity.Property(e => e.Reason).HasMaxLength(256).IsRequired();
        });
    }
}
