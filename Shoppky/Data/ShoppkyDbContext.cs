using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Shoppky.Models;

namespace Shoppky.Data
{
    public class ShoppkyDbContext : DbContext, IDataProtectionKeyContext
    {
        public ShoppkyDbContext(DbContextOptions<ShoppkyDbContext> options) : base(options)
        {
        }

        public DbSet<Product> Products => Set<Product>();
        public DbSet<ProductSpec> ProductSpecs => Set<ProductSpec>();
        public DbSet<Store> Stores => Set<Store>();
        public DbSet<Offer> Offers => Set<Offer>();
        public DbSet<AdminUser> AdminUsers => Set<AdminUser>();

        /// <summary>Keys for cookie/antiforgery encryption, shared by every app instance.</summary>
        public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Product>(b =>
            {
                b.Property(p => p.Name).HasMaxLength(200).IsRequired();
                b.Property(p => p.Brand).HasMaxLength(100);
                b.Property(p => p.Category).HasMaxLength(100).IsRequired();
                b.Property(p => p.Summary).HasMaxLength(500);
                b.Property(p => p.ImageUrl).HasMaxLength(2048);
                b.Property(p => p.Rating).HasPrecision(3, 2);

                b.HasIndex(p => p.Category);
                b.HasIndex(p => p.Brand);
                b.HasIndex(p => new { p.IsPublished, p.IsFeatured });

                b.HasMany(p => p.Specs).WithOne(s => s.Product!).HasForeignKey(s => s.ProductId).OnDelete(DeleteBehavior.Cascade);
                b.HasMany(p => p.Offers).WithOne(o => o.Product!).HasForeignKey(o => o.ProductId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ProductSpec>(b =>
            {
                b.Property(s => s.Group).HasMaxLength(100).IsRequired();
                b.Property(s => s.Name).HasMaxLength(100).IsRequired();
                b.Property(s => s.Value).HasMaxLength(500).IsRequired();
                b.HasIndex(s => new { s.ProductId, s.SortOrder });
            });

            modelBuilder.Entity<Store>(b =>
            {
                b.Property(s => s.Name).HasMaxLength(100).IsRequired();
                b.Property(s => s.WebsiteUrl).HasMaxLength(2048);
                b.HasIndex(s => s.Name).IsUnique();

                // A store with offers cannot be deleted; deactivate it instead.
                b.HasMany(s => s.Offers).WithOne(o => o.Store!).HasForeignKey(o => o.StoreId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Offer>(b =>
            {
                b.Property(o => o.Price).HasPrecision(18, 2);
                b.Property(o => o.OriginalPrice).HasPrecision(18, 2);
                b.Property(o => o.Url).HasMaxLength(2048).IsRequired();
                b.HasIndex(o => new { o.ProductId, o.StoreId }).IsUnique();
            });

            modelBuilder.Entity<AdminUser>(b =>
            {
                b.Property(u => u.Username).HasMaxLength(100).IsRequired();
                b.Property(u => u.Email).HasMaxLength(256).IsRequired();
                b.Property(u => u.PasswordHash).IsRequired();
                b.Property(u => u.FullName).HasMaxLength(200);
                b.Property(u => u.SecurityStamp).HasMaxLength(64).IsRequired();
                b.HasIndex(u => u.Username).IsUnique();
                b.HasIndex(u => u.Email).IsUnique();
            });
        }
    }
}
