using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SkyLoyalty.Data.Sqlite;

internal sealed class SkyLoyaltyDbContext : DbContext
{
    public SkyLoyaltyDbContext(DbContextOptions<SkyLoyaltyDbContext> options) : base(options) { }

    public DbSet<CustomerRow> Customers => Set<CustomerRow>();
    public DbSet<PointEntryRow> PointEntries => Set<PointEntryRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // SQLite has no native DateTimeOffset ordering support; store as a
        // signed 64-bit Unix-milliseconds value so ORDER BY and range filters
        // execute in SQL. The offset is not preserved — reads reconstruct the
        // DateTimeOffset in the local timezone, which matches how the app
        // renders timestamps at the counter (§9.2 ar-JO culture).
        var dateTimeOffsetConverter = new ValueConverter<DateTimeOffset, long>(
            v => v.ToUnixTimeMilliseconds(),
            v => DateTimeOffset.FromUnixTimeMilliseconds(v).ToLocalTime());

        var customer = modelBuilder.Entity<CustomerRow>();
        customer.ToTable("Customers");
        customer.HasKey(x => x.Id);
        customer.Property(x => x.Id).HasMaxLength(64);
        customer.Property(x => x.Code).HasMaxLength(64);
        customer.Property(x => x.Name).HasMaxLength(200);
        customer.Property(x => x.Mobile).HasMaxLength(32);
        customer.Property(x => x.JoinedAt).HasConversion(dateTimeOffsetConverter);
        customer.HasIndex(x => x.Mobile);
        customer.HasIndex(x => x.Code);

        var entry = modelBuilder.Entity<PointEntryRow>();
        entry.ToTable("PointEntries");
        entry.HasKey(x => x.RowId);
        entry.Property(x => x.RowId).ValueGeneratedOnAdd();
        entry.Property(x => x.CustomerId).HasMaxLength(64);
        entry.Property(x => x.Operator).HasMaxLength(64);
        entry.Property(x => x.Invoice).HasColumnType("TEXT");
        entry.Property(x => x.Ts).HasConversion(dateTimeOffsetConverter);
        entry.HasIndex(x => x.CustomerId);
        entry.HasIndex(x => x.Ts);
    }
}
