using Microsoft.EntityFrameworkCore;
using VendorConnect.Api.Modules.Identity.Entities;

namespace VendorConnect.Api.Data;

/// <summary>
/// Entity Framework Core DbContext connected to the shared Agave SQL Server database.
/// </summary>
public sealed class VendorConnectDbContext(DbContextOptions<VendorConnectDbContext> options) : DbContext(options)
{
    public DbSet<VcUser> VcUsers => Set<VcUser>();
    public DbSet<VcAuthSession> VcAuthSessions => Set<VcAuthSession>();
    public DbSet<KVendor> KVendors => Set<KVendor>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<VcUser>(e =>
        {
            e.ToTable("VC_Users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(256).IsRequired();
            e.Property(x => x.VendorName).HasMaxLength(256);
            e.HasIndex(x => x.VendorId);
        });

        modelBuilder.Entity<VcAuthSession>(e =>
        {
            e.ToTable("VC_AuthSessions");
            e.HasKey(x => x.SessionId);
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            e.Property(x => x.VendorName).HasMaxLength(256);
            e.Property(x => x.RolesCsv).HasMaxLength(500).IsRequired();
            e.Property(x => x.CurrentRefreshTokenHash).HasColumnType("binary(32)").IsRequired();
            e.Property(x => x.PreviousRefreshTokenHash).HasColumnType("binary(32)");
            e.HasIndex(x => x.CurrentRefreshTokenHash).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.ExpiresAtUtc);
        });

        modelBuilder.Entity<KVendor>(e =>
        {
            e.ToTable("K_Vendors", "dbo", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.VendorId);
            e.Property(x => x.VendorId).HasColumnName("Vendor_ID");
            e.Property(x => x.VendorName).HasColumnName("Vendor_Name");
            e.Property(x => x.EmailId).HasColumnName("Email_ID");
            e.Property(x => x.Gstin).HasColumnName("GSTIN");
            e.Property(x => x.Status).HasColumnName("Status");
        });
    }
}
