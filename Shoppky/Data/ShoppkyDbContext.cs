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
        public DbSet<PriceHistoryEntry> PriceHistory => Set<PriceHistoryEntry>();
        public DbSet<Review> Reviews => Set<Review>();
        public DbSet<PriceAlert> PriceAlerts => Set<PriceAlert>();

        /// <summary>Keys for cookie/antiforgery encryption, shared by every app instance.</summary>
        public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            RecordPriceHistory();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            RecordPriceHistory();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        /// <summary>
        /// Adds a price-history row for every offer that is new or whose price or stock changed,
        /// so history is kept however the offer was edited (admin form, CSV import, seeding).
        /// Bulk ExecuteUpdate calls bypass this; they must not change Price or InStock.
        /// </summary>
        private void RecordPriceHistory()
        {
            var now = DateTime.UtcNow;
            foreach (var entry in ChangeTracker.Entries<Offer>().ToList())
            {
                var changed = entry.State == EntityState.Added
                    || (entry.State == EntityState.Modified
                        && (!Equals(entry.OriginalValues[nameof(Offer.Price)], entry.CurrentValues[nameof(Offer.Price)])
                            || !Equals(entry.OriginalValues[nameof(Offer.InStock)], entry.CurrentValues[nameof(Offer.InStock)])));
                if (!changed)
                    continue;

                PriceHistory.Add(new PriceHistoryEntry
                {
                    Offer = entry.Entity,
                    Price = entry.Entity.Price,
                    InStock = entry.Entity.InStock,
                    RecordedAt = now,
                });
            }
        }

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

            modelBuilder.Entity<PriceHistoryEntry>(b =>
            {
                b.Property(h => h.Price).HasPrecision(18, 2);
                b.HasIndex(h => new { h.OfferId, h.RecordedAt });
                b.HasOne(h => h.Offer).WithMany().HasForeignKey(h => h.OfferId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Review>(b =>
            {
                b.Property(r => r.AuthorName).HasMaxLength(100).IsRequired();
                b.Property(r => r.Title).HasMaxLength(150);
                b.Property(r => r.Body).HasMaxLength(4000).IsRequired();
                b.HasIndex(r => new { r.ProductId, r.Status, r.CreatedAt });
                b.HasIndex(r => new { r.Status, r.CreatedAt });
                b.HasOne(r => r.Product).WithMany().HasForeignKey(r => r.ProductId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<PriceAlert>(b =>
            {
                b.Property(a => a.Email).HasMaxLength(256).IsRequired();
                b.Property(a => a.TargetPrice).HasPrecision(18, 2);
                b.Property(a => a.Token).HasMaxLength(64).IsRequired();
                b.HasIndex(a => a.Token).IsUnique();
                b.HasIndex(a => new { a.Email, a.ProductId });
                b.HasIndex(a => new { a.ConfirmedAt, a.NotifiedAt, a.CancelledAt });
                b.HasOne(a => a.Product).WithMany().HasForeignKey(a => a.ProductId).OnDelete(DeleteBehavior.Cascade);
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
