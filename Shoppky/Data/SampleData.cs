using Microsoft.EntityFrameworkCore;
using Shoppky.Models;

namespace Shoppky.Data
{
    /// <summary>
    /// Demo catalog for development. Prices are illustrative, and "Buy" links point to each
    /// store's search page rather than a specific listing. Runs only when the catalog is empty.
    /// </summary>
    public static class SampleData
    {
        public static async Task SeedAsync(ShoppkyDbContext db, CancellationToken ct = default)
        {
            if (await db.Products.AnyAsync(ct))
                return;

            var stores = await EnsureStoresAsync(db, ct);

            foreach (var g in Gadgets)
            {
                var product = new Product
                {
                    Name = g.Name,
                    Brand = g.Brand,
                    Category = g.Category,
                    Summary = g.Summary,
                    Description = g.Summary,
                    Rating = g.Rating,
                    ReviewCount = g.Reviews,
                    IsPublished = true,
                    IsFeatured = g.Featured,
                };

                var order = 0;
                foreach (var (group, name, value) in g.Specs)
                    product.Specs.Add(new ProductSpec { Group = group, Name = name, Value = value, SortOrder = order++ });

                foreach (var (storeName, price, mrp, inStock) in g.Offers)
                {
                    var store = stores[storeName];
                    product.Offers.Add(new Offer
                    {
                        Store = store,
                        Price = price,
                        OriginalPrice = mrp,
                        InStock = inStock,
                        Url = SearchUrl(storeName, g.Name),
                    });
                }

                db.Products.Add(product);
            }

            await db.SaveChangesAsync(ct); // also records today's price for every offer

            AddDemoPriceHistory(db);
            AddDemoReviews(db);
            await db.SaveChangesAsync(ct);
        }

        /// <summary>
        /// Made-up earlier prices (somewhat higher than today's, drifting down) so the price-history
        /// chart has something to show in a fresh demo database. Deterministic per offer.
        /// </summary>
        private static void AddDemoPriceHistory(ShoppkyDbContext db)
        {
            var offers = db.ChangeTracker.Entries<Offer>().Select(e => e.Entity).ToList();
            var daysAgo = new[] { 88, 74, 61, 47, 33, 21, 9 };
            foreach (var offer in offers)
            {
                var random = new Random(offer.Id * 7919);
                for (var i = 0; i < daysAgo.Length; i++)
                {
                    // From up to ~14% above today's price at the start to ~0–4% near the end.
                    var premium = (decimal)(random.NextDouble() * 0.04 + 0.10 * (daysAgo.Length - 1 - i) / (daysAgo.Length - 1));
                    var price = offer.Price >= 1000
                        ? Math.Round(offer.Price * (1 + premium) / 100) * 100 - 1
                        : Math.Round(offer.Price * (1 + premium));
                    db.PriceHistory.Add(new PriceHistoryEntry
                    {
                        OfferId = offer.Id,
                        Price = Math.Max(price, offer.Price),
                        InStock = offer.InStock || i < daysAgo.Length - 2,
                        RecordedAt = DateTime.UtcNow.Date.AddDays(-daysAgo[i]).AddHours(6),
                    });
                }
            }
        }

        /// <summary>A few approved sample reviews, marked as samples, for the demo database.</summary>
        private static void AddDemoReviews(ShoppkyDbContext db)
        {
            var products = db.ChangeTracker.Entries<Product>().Select(e => e.Entity).ToList();
            var samples = new (string Product, string Author, int Rating, string Title, string Body)[]
            {
                ("Sony WH-1000XM5", "Sample reviewer", 5, "Sample review: great on flights",
                    "This is a sample review for the demo site. Noise cancelling is excellent and the battery easily lasts a long trip."),
                ("Sony WH-1000XM5", "Sample reviewer", 4, "Sample review: comfortable, but no folding",
                    "This is a sample review for the demo site. Very comfortable for hours, though the case is bulky because they don't fold."),
                ("Samsung Galaxy S24", "Sample reviewer", 4, "Sample review: compact and fast",
                    "This is a sample review for the demo site. Great size for one hand; battery gets through a normal day."),
            };
            foreach (var s in samples)
            {
                var product = products.FirstOrDefault(p => p.Name == s.Product);
                if (product == null)
                    continue;
                db.Reviews.Add(new Review
                {
                    ProductId = product.Id,
                    AuthorName = s.Author,
                    Rating = s.Rating,
                    Title = s.Title,
                    Body = s.Body,
                    Status = ReviewStatus.Approved,
                    CreatedAt = DateTime.UtcNow.AddDays(-3),
                    ModeratedAt = DateTime.UtcNow.AddDays(-2),
                });
            }
        }

        private static async Task<Dictionary<string, Store>> EnsureStoresAsync(ShoppkyDbContext db, CancellationToken ct)
        {
            var existing = await db.Stores.ToDictionaryAsync(s => s.Name, ct);
            foreach (var (name, url) in StoreSites)
            {
                if (!existing.ContainsKey(name))
                {
                    var store = new Store { Name = name, WebsiteUrl = url, IsActive = true };
                    db.Stores.Add(store);
                    existing[name] = store;
                }
            }
            return existing;
        }

        private static readonly (string Name, string Url)[] StoreSites =
        {
            ("Amazon", "https://www.amazon.in/"),
            ("Flipkart", "https://www.flipkart.com/"),
            ("Croma", "https://www.croma.com/"),
            ("Reliance Digital", "https://www.reliancedigital.in/"),
        };

        private static string SearchUrl(string store, string query)
        {
            var q = Uri.EscapeDataString(query);
            return store switch
            {
                "Amazon" => $"https://www.amazon.in/s?k={q}",
                "Flipkart" => $"https://www.flipkart.com/search?q={q}",
                "Croma" => $"https://www.croma.com/searchB?q={q}",
                _ => $"https://www.reliancedigital.in/search?q={q}",
            };
        }

        private sealed record Gadget(
            string Name, string Brand, string Category, string Summary, decimal Rating, int Reviews, bool Featured,
            (string Group, string Name, string Value)[] Specs,
            (string Store, decimal Price, decimal? Mrp, bool InStock)[] Offers);

        private static readonly Gadget[] Gadgets =
        {
            new("Sony WH-1000XM5", "Sony", "Headphones",
                "Industry-leading noise cancelling wireless headphones with 30-hour battery.", 4.5m, 18250, true,
                new[] {
                    ("Audio", "Driver size", "30 mm"), ("Audio", "Noise cancelling", "Active (8 microphones)"),
                    ("Battery", "Battery life", "Up to 30 hours (ANC on)"), ("Battery", "Charging", "USB-C, 3 min = 3 hours"),
                    ("Connectivity", "Bluetooth", "5.2"), ("Connectivity", "Codecs", "SBC, AAC, LDAC"),
                    ("Design", "Weight", "250 g"),
                },
                new[] { ("Amazon", 26990m, (decimal?)34990m, true), ("Flipkart", 27499m, (decimal?)34990m, true), ("Croma", 28990m, (decimal?)34990m, true) }),

            new("Apple AirPods Pro (2nd generation)", "Apple", "Headphones",
                "In-ear earbuds with adaptive noise cancellation and USB-C MagSafe case.", 4.6m, 9420, false,
                new[] {
                    ("Audio", "Noise cancelling", "Active, Adaptive Audio"), ("Audio", "Spatial audio", "Yes, personalised"),
                    ("Battery", "Battery life", "Up to 6 hours (30 with case)"), ("Battery", "Charging", "USB-C, MagSafe, Qi"),
                    ("Connectivity", "Bluetooth", "5.3"), ("Design", "Water resistance", "IP54"),
                },
                new[] { ("Amazon", 21900m, (decimal?)24900m, true), ("Flipkart", 22499m, (decimal?)24900m, true), ("Reliance Digital", 23900m, (decimal?)24900m, false) }),

            new("Samsung Galaxy S24", "Samsung", "Smartphones",
                "Compact flagship with 6.2-inch 120Hz display and Galaxy AI features.", 4.4m, 6230, true,
                new[] {
                    ("Display", "Size", "6.2 inches"), ("Display", "Type", "Dynamic AMOLED 2X, 120 Hz"),
                    ("Performance", "Processor", "Exynos 2400"), ("Performance", "RAM", "8 GB"), ("Performance", "Storage", "256 GB"),
                    ("Camera", "Rear", "50 MP + 12 MP + 10 MP"), ("Camera", "Front", "12 MP"),
                    ("Battery", "Capacity", "4000 mAh"), ("Battery", "Charging", "25 W wired, 15 W wireless"),
                    ("Design", "Weight", "167 g"), ("Design", "Water resistance", "IP68"),
                },
                new[] { ("Amazon", 64999m, (decimal?)79999m, true), ("Flipkart", 63999m, (decimal?)79999m, true), ("Croma", 66999m, (decimal?)79999m, true), ("Reliance Digital", 65999m, (decimal?)79999m, true) }),

            new("Google Pixel 8", "Google", "Smartphones",
                "Pixel camera smarts with Tensor G3 and seven years of OS updates.", 4.3m, 3110, true,
                new[] {
                    ("Display", "Size", "6.2 inches"), ("Display", "Type", "OLED, 120 Hz"),
                    ("Performance", "Processor", "Google Tensor G3"), ("Performance", "RAM", "8 GB"), ("Performance", "Storage", "128 GB"),
                    ("Camera", "Rear", "50 MP + 12 MP"), ("Camera", "Front", "10.5 MP"),
                    ("Battery", "Capacity", "4575 mAh"), ("Battery", "Charging", "27 W wired, 18 W wireless"),
                    ("Design", "Weight", "187 g"), ("Design", "Water resistance", "IP68"),
                },
                new[] { ("Flipkart", 52999m, (decimal?)75999m, true), ("Croma", 54999m, (decimal?)75999m, false), ("Reliance Digital", 55499m, (decimal?)75999m, true) }),

            new("Apple MacBook Air 13 (M3)", "Apple", "Laptops",
                "Thin and fanless 13-inch laptop with Apple M3 chip and 18-hour battery.", 4.7m, 2870, true,
                new[] {
                    ("Display", "Size", "13.6 inches"), ("Display", "Resolution", "2560 x 1664"),
                    ("Performance", "Processor", "Apple M3 (8-core CPU)"), ("Performance", "RAM", "8 GB"), ("Performance", "Storage", "256 GB SSD"),
                    ("Battery", "Battery life", "Up to 18 hours"), ("Design", "Weight", "1.24 kg"),
                    ("Connectivity", "Ports", "2x Thunderbolt / USB 4, MagSafe 3, 3.5 mm"),
                },
                new[] { ("Amazon", 99990m, (decimal?)114900m, true), ("Croma", 104900m, (decimal?)114900m, true), ("Reliance Digital", 102900m, (decimal?)114900m, true) }),

            new("Dell XPS 13", "Dell", "Laptops",
                "Premium 13-inch Windows ultrabook with Intel Core Ultra processor.", 4.2m, 640, false,
                new[] {
                    ("Display", "Size", "13.4 inches"), ("Display", "Resolution", "1920 x 1200"),
                    ("Performance", "Processor", "Intel Core Ultra 7 155H"), ("Performance", "RAM", "16 GB"), ("Performance", "Storage", "512 GB SSD"),
                    ("Battery", "Battery life", "Up to 13 hours"), ("Design", "Weight", "1.19 kg"),
                    ("Connectivity", "Ports", "2x Thunderbolt 4"),
                },
                new[] { ("Amazon", 139990m, (decimal?)159990m, true), ("Croma", 142990m, (decimal?)159990m, true) }),

            new("Apple Watch Series 9", "Apple", "Wearables",
                "Smartwatch with S9 chip, double-tap gesture and brighter display.", 4.5m, 4120, false,
                new[] {
                    ("Display", "Size", "45 mm"), ("Display", "Brightness", "Up to 2000 nits"),
                    ("Health", "Sensors", "ECG, blood oxygen, temperature"), ("Battery", "Battery life", "Up to 18 hours"),
                    ("Design", "Water resistance", "50 m"),
                },
                new[] { ("Amazon", 41900m, (decimal?)44900m, true), ("Flipkart", 42900m, (decimal?)44900m, true), ("Croma", 44900m, null, true) }),

            new("Anker PowerCore 26800", "Anker", "Accessories",
                "High-capacity power bank that charges three devices at once.", 4.4m, 15234, false,
                new[] {
                    ("Battery", "Capacity", "26800 mAh"), ("Battery", "Output", "3x USB-A, 18 W"),
                    ("Design", "Weight", "490 g"),
                },
                new[] { ("Amazon", 4199m, (decimal?)5999m, true), ("Flipkart", 4499m, (decimal?)5999m, true) }),
        };
    }
}
