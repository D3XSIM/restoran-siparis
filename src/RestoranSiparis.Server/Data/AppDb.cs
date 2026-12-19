using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Data;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<DiningTable> Tables => Set<DiningTable>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<PrintJob> PrintJobs => Set<PrintJob>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Device> Devices => Set<Device>();

    public Task<Business> GetBusinessAsync() => Businesses.SingleAsync();

    protected override void ConfigureConventions(ModelConfigurationBuilder config)
    {
        config.Properties<ThemeMode>().HaveConversion<string>();
        config.Properties<CornerStyle>().HaveConversion<string>();
        config.Properties<DeviceRole>().HaveConversion<string>();
        config.Properties<ItemStatus>().HaveConversion<string>();
        config.Properties<PaymentMethod>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Business>().Property(b => b.Id).ValueGeneratedNever();
        model.Entity<Submission>().Property(s => s.Id).ValueGeneratedNever();
        model.Entity<PrintJob>().Property(j => j.Id).ValueGeneratedNever();
        model.Entity<PrintJob>().Property(j => j.Receipt).HasConversion(
            receipt => JsonSerializer.Serialize(receipt, JsonSerializerOptions.Default),
            json => JsonSerializer.Deserialize<Receipt>(json, JsonSerializerOptions.Default)!);
        model.Entity<Payment>().Property(p => p.Id).ValueGeneratedNever();

        model.Entity<Section>().HasMany(s => s.Tables).WithOne(t => t.Section).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Category>().HasMany(c => c.Products).WithOne(p => p.Category).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Product>().ToTable(t => t.HasCheckConstraint("CK_Product_Stock", "\"Stock\" >= 0"));
        model.Entity<Product>().Property(p => p.OptionGroups).HasConversion(
            groups => ToJson(groups),
            json => JsonSerializer.Deserialize<List<OptionGroup>>(json, JsonSerializerOptions.Default)!,
            new ValueComparer<List<OptionGroup>>((a, b) => ToJson(a) == ToJson(b), groups => ToJson(groups).GetHashCode(), groups => groups));

        model.Entity<Order>(order =>
        {
            order.HasOne(o => o.Table).WithMany().OnDelete(DeleteBehavior.Restrict);
            order.HasIndex(o => o.TableId).IsUnique().HasFilter("\"IsOpen\" = 1").HasDatabaseName("UX_Order_OpenTable");
        });
        model.Entity<OrderItem>(item =>
        {
            item.HasOne(i => i.Product).WithMany().OnDelete(DeleteBehavior.Restrict);
            item.HasIndex(i => i.Status);
        });
        model.Entity<Device>().HasIndex(d => d.TokenHash).IsUnique();
    }

    private static string ToJson(List<OptionGroup>? groups) => JsonSerializer.Serialize(groups, JsonSerializerOptions.Default);
}

/// <summary>Yalnızca "dotnet ef migrations add" komutu kullanır.</summary>
public class DesignTimeDbFactory : IDesignTimeDbContextFactory<AppDb>
{
    public AppDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDb>().UseSqlite("Data Source=design-time.db").Options);
}
