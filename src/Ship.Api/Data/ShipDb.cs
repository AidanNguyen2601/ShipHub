using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;

namespace Ship.Api.Data;

public partial class ShipDb(DbContextOptions<ShipDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<AuditLog> Audit => Set<AuditLog>();
    public DbSet<PermGroup> PermGroups => Set<PermGroup>();
    public DbSet<StoredFile> Files => Set<StoredFile>();
    public DbSet<ReportDef> ReportDefs => Set<ReportDef>();
    public DbSet<Board> Boards => Set<Board>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<TaxRate> TaxRates => Set<TaxRate>();
    public DbSet<Region> Regions => Set<Region>();
    public DbSet<VehicleType> VehicleTypes => Set<VehicleType>();
    public DbSet<Tariff> Tariffs => Set<Tariff>();
    public DbSet<Extra> Extras => Set<Extra>();
    public DbSet<PeakRule> Peaks => Set<PeakRule>();
    public DbSet<Voucher> Vouchers => Set<Voucher>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Place> Places => Set<Place>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Stop> Stops => Set<Stop>();
    public DbSet<TollFee> TollFees => Set<TollFee>();
    public DbSet<OrderEvent> Events => Set<OrderEvent>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<TrackPoint> Track => Set<TrackPoint>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Txn> Txns => Set<Txn>();
    public DbSet<Entry> Entries => Set<Entry>();
    public DbSet<CashRequest> Cash => Set<CashRequest>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Hook> Hooks => Set<Hook>();
    public DbSet<Notice> Notices => Set<Notice>();
    public DbSet<Device> Devices => Set<Device>();

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        c.Properties<decimal>().HavePrecision(18, 2);
        c.Properties<Enum>().HaveConversion<string>().HaveMaxLength(20);
        c.Properties<string>().HaveMaxLength(300);
        c.Properties<DateTimeOffset>().HaveConversion<UtcConverter>();
    }
    private class UtcConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, DateTimeOffset>(v => v.ToUniversalTime(), v => v);

    protected override void OnModelCreating(ModelBuilder b)
    {
        foreach (var fk in b.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()).ToList()) fk.DeleteBehavior = DeleteBehavior.Restrict;
        void Long<T>(int max, params string[] names) where T : class { foreach (var n in names) b.Entity<T>().Property(n).HasMaxLength(max); }
        void Text<T>(params string[] names) where T : class { foreach (var n in names) b.Entity<T>().Property(n).HasColumnType("text").Metadata.SetMaxLength(null); }
        Long<AuditLog>(500, "Detail"); Long<Order>(1000, "Note", "Review"); Long<Customer>(1000, "Note"); Long<TicketNote>(2000, "Text"); Long<Hook>(500, "Error"); Long<Driver>(500, "StatusNote");
        Text<Order>("Line"); Text<Trip>("Line"); Text<Hook>("Body");

        b.Entity<User>().HasIndex(x => x.UserName).IsUnique();
        b.Entity<PermGroup>().HasIndex(x => x.Name).IsUnique();
        b.Entity<PermGroup>().HasIndex(x => x.System).IsUnique();
        b.Entity<AuditLog>(e =>
        {
            e.HasIndex(x => x.At);
            e.Property(x => x.Who).HasMaxLength(100);
            e.Property(x => x.Ip).HasMaxLength(64);
            e.Property(x => x.Changes).HasColumnType("jsonb").HasDefaultValueSql("'[]'").HasConversion(v => JsonSerializer.Serialize(v, JsonSerializerOptions.Web), v => JsonSerializer.Deserialize<List<Change>>(v, JsonSerializerOptions.Web)!,
                new ValueComparer<List<Change>>((x, y) => x!.SequenceEqual(y!), v => v.Count, v => v.ToList()));
        });
        b.Entity<StoredFile>().HasIndex(x => x.Owner);
        b.Entity<ReportDef>(e => { e.HasIndex(x => x.Name).IsUnique(); e.Property(x => x.Sql).HasColumnType("text").Metadata.SetMaxLength(null); e.Property(x => x.Note).HasMaxLength(1000); e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull); });
        b.Entity<Board>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique().AreNullsDistinct(false);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Widgets).HasColumnType("jsonb").HasConversion(v => JsonSerializer.Serialize(v, JsonSerializerOptions.Web), v => JsonSerializer.Deserialize<List<Widget>>(v, JsonSerializerOptions.Web)!,
                new ValueComparer<List<Widget>>((x, y) => x!.SequenceEqual(y!), v => v.Count, v => v.ToList()));
        });
        b.Entity<TaxRate>().HasIndex(x => x.From).IsUnique();
        b.Entity<Region>().HasIndex(x => x.Code).IsUnique();
        b.Entity<VehicleType>().HasIndex(x => x.Code).IsUnique();
        b.Entity<Tariff>(e =>
        {
            e.HasIndex(x => new { x.RegionId, x.VehicleTypeId, x.Service }).IsUnique();
            e.HasOne<Region>().WithMany().HasForeignKey(x => x.RegionId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Tiers).HasColumnType("jsonb").HasConversion(v => JsonSerializer.Serialize(v, JsonSerializerOptions.Web), v => JsonSerializer.Deserialize<List<Tier>>(v, JsonSerializerOptions.Web)!,
                new ValueComparer<List<Tier>>((x, y) => JsonSerializer.Serialize(x, JsonSerializerOptions.Web) == JsonSerializer.Serialize(y, JsonSerializerOptions.Web), v => v.Count, v => v.Select(t => new Tier { To = t.To, Price = t.Price }).ToList()));
        });
        b.Entity<Extra>().HasIndex(x => x.Code).IsUnique();
        b.Entity<PeakRule>().HasOne<Region>().WithMany().HasForeignKey(x => x.RegionId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Voucher>(e => { e.HasIndex(x => x.Code).IsUnique(); e.ToTable(t => t.HasCheckConstraint("CK_Voucher_Used", "\"MaxUses\" = 0 OR \"Used\" <= \"MaxUses\"")); });
        b.Entity<Customer>(e => { e.HasIndex(x => x.Phone).IsUnique(); e.HasIndex(x => x.ApiKeyHash).IsUnique().HasFilter("\"ApiKeyHash\" <> ''"); });
        b.Entity<Place>(e => { e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade); });
        b.Entity<Driver>(e => { e.HasIndex(x => x.Phone).IsUnique(); e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.Online, x.VehicleTypeId }); });
        b.Entity<Order>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.RegionId, x.Status });
            e.HasIndex(x => new { x.CustomerId, x.CreatedAt });
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.DoneAt);
            e.HasOne(x => x.Trip).WithMany(x => x.Orders).HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Stops).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Extras).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.TollFees).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Voucher>().WithMany().HasForeignKey(x => x.VoucherId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Stop>(e => { e.HasIndex(x => new { x.OrderId, x.Seq }).IsUnique(); e.HasIndex(x => x.Phone); e.HasIndex(x => x.Ref).HasFilter("\"Ref\" <> ''"); });
        b.Entity<OrderEvent>().HasIndex(x => x.OrderId);
        b.Entity<Trip>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.RegionId, x.Status });
            // Một tài xế chỉ chạy một chuyến tại một thời điểm.
            e.HasIndex(x => x.DriverId).IsUnique().HasFilter("\"Status\" = 'Active'").HasDatabaseName("UX_Trip_Driver");
            e.HasMany(x => x.Offers).WithOne().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Offer>(e =>
        {
            // Một chuyến chỉ mời một người, một người chỉ có một lời mời.
            e.HasIndex(x => x.TripId).IsUnique().HasFilter("\"Answer\" IS NULL").HasDatabaseName("UX_Offer_Trip");
            e.HasIndex(x => x.DriverId).IsUnique().HasFilter("\"Answer\" IS NULL").HasDatabaseName("UX_Offer_Driver");
            e.HasIndex(x => new { x.DriverId, x.SentAt });
        });
        b.Entity<TrackPoint>(e => { e.HasIndex(x => new { x.TripId, x.At }); e.HasIndex(x => x.At); });
        b.Entity<Account>(e =>
        {
            e.HasIndex(x => new { x.Kind, x.DriverId }).IsUnique().HasFilter("\"DriverId\" IS NOT NULL");
            e.HasIndex(x => new { x.Kind, x.CustomerId }).IsUnique().HasFilter("\"CustomerId\" IS NOT NULL");
            e.ToTable(t => { t.HasCheckConstraint("CK_Account_Held", "\"Held\" >= 0"); t.HasCheckConstraint("CK_Account_Cod", "\"Kind\" <> 'Cod' OR \"Balance\" >= \"Held\""); });
        });
        b.Entity<Txn>(e => { e.HasIndex(x => x.At); e.HasIndex(x => x.OrderId); e.HasIndex(x => x.ReverseOf).IsUnique().HasFilter("\"ReverseOf\" IS NOT NULL"); e.HasMany(x => x.Entries).WithOne(x => x.Txn).HasForeignKey(x => x.TxnId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<Entry>().HasIndex(x => new { x.AccountId, x.Id });
        b.Entity<CashRequest>(e => { e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.Status, x.Kind }); e.HasIndex(x => x.BankRef).IsUnique().HasFilter("\"BankRef\" <> ''").HasDatabaseName("UX_Cash_Ref"); });
        b.Entity<Ticket>(e => { e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => x.Status); e.HasMany(x => x.Notes).WithOne().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade); });
        b.Entity<Notice>(e =>
        {
            e.HasIndex(x => new { x.DriverId, x.Id }).HasFilter("\"DriverId\" IS NOT NULL");
            e.HasIndex(x => new { x.CustomerId, x.Id }).HasFilter("\"CustomerId\" IS NOT NULL");
            e.HasIndex(x => x.NextAt).HasFilter("\"Push\" AND \"PushedAt\" IS NULL");
            e.HasIndex(x => x.At);
            e.HasOne<Driver>().WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Device>(e =>
        {
            e.HasIndex(x => x.Token).IsUnique();
            e.HasIndex(x => x.DriverId);
            e.HasIndex(x => x.CustomerId);
            e.HasOne<Driver>().WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Hook>().HasIndex(x => x.NextAt).HasFilter("\"DoneAt\" IS NULL");
    }
}

public class DesignTime : IDesignTimeDbContextFactory<ShipDb>
{
    public ShipDb CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<ShipDb>().UseNpgsql("Host=localhost;Database=design").Options);
}
