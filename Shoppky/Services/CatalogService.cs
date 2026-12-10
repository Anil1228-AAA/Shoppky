using Microsoft.EntityFrameworkCore;
using Shoppky.Data;
using Shoppky.Models;
using Shoppky.ViewModels;

namespace Shoppky.Services
{
    /// <summary>Read-side queries for the public site. Only published gadgets and active stores are visible.</summary>
    public class CatalogService
    {
        public const int PageSize = 12;
        private const int MaxSearchTerms = 5;

        private readonly ShoppkyDbContext _db;

        public CatalogService(ShoppkyDbContext db)
        {
            _db = db;
        }

        private IQueryable<Product> Published => _db.Products.AsNoTracking().Where(p => p.IsPublished);

        /// <summary>
        /// Cards show one rating: the store rating entered by admins and approved reviews written on
        /// this site, averaged together with each review counting once. Translated to SQL so the
        /// catalog can sort and page by it.
        /// </summary>
        private IQueryable<GadgetCard> ToCards(IQueryable<Product> products) =>
            products
                .Select(p => new
                {
                    Product = p,
                    SiteCount = _db.Reviews.Count(r => r.ProductId == p.Id && r.Status == ReviewStatus.Approved),
                    SiteSum = _db.Reviews.Where(r => r.ProductId == p.Id && r.Status == ReviewStatus.Approved).Sum(r => r.Rating),
                })
                .Select(x => new GadgetCard
                {
                    Id = x.Product.Id,
                    Name = x.Product.Name,
                    Brand = x.Product.Brand,
                    Category = x.Product.Category,
                    Summary = x.Product.Summary,
                    ImageUrl = x.Product.ImageUrl,
                    ReviewCount = x.Product.ReviewCount + x.SiteCount,
                    // Computed as float: in decimal, SQL Server would cast ReviewCount to Rating's
                    // decimal(3,2) column type and overflow for counts of 10 or more.
                    Rating = x.Product.ReviewCount + x.SiteCount == 0
                        ? 0m
                        : (decimal)(((double)x.Product.Rating * x.Product.ReviewCount + x.SiteSum) / (x.Product.ReviewCount + x.SiteCount)),
                    CreatedAt = x.Product.CreatedAt,
                    BestPrice = x.Product.Offers.Where(o => o.InStock && o.Store!.IsActive).Min(o => (decimal?)o.Price),
                    StoreCount = x.Product.Offers.Count(o => o.Store!.IsActive),
                });

        /// <summary>The same combined rating as on cards, for products already loaded.</summary>
        public static (decimal Rating, int Count) CombineRatings(decimal storeRating, int storeCount, int siteSum, int siteCount)
        {
            var count = storeCount + siteCount;
            return count == 0 ? (0m, 0) : ((storeRating * storeCount + siteSum) / count, count);
        }

        public async Task<CatalogViewModel> SearchAsync(CatalogQuery query, IReadOnlyList<int> compareIds, CancellationToken ct = default)
        {
            query.Normalize();
            var products = Published;

            if (query.Q != null)
            {
                // Lower-case both sides so matching ignores case on every provider: SQL Server's
                // default collation already does, but the in-memory provider compares ordinally.
                foreach (var raw in query.Q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(MaxSearchTerms))
                {
                    var term = raw.ToLower();
                    products = products.Where(p =>
                        p.Name.ToLower().Contains(term)
                        || (p.Brand != null && p.Brand.ToLower().Contains(term))
                        || p.Category.ToLower().Contains(term)
                        || (p.Summary != null && p.Summary.ToLower().Contains(term)));
                }
            }
            if (query.Category != null)
                products = products.Where(p => p.Category == query.Category);
            if (query.Brand != null)
                products = products.Where(p => p.Brand == query.Brand);

            var cards = ToCards(products);
            if (query.MinPrice.HasValue)
                cards = cards.Where(c => c.BestPrice >= query.MinPrice);
            if (query.MaxPrice.HasValue)
                cards = cards.Where(c => c.BestPrice <= query.MaxPrice);

            cards = query.Sort switch
            {
                // Gadgets without an in-stock price go last when sorting by price.
                CatalogSort.PriceLow => cards.OrderBy(c => c.BestPrice == null).ThenBy(c => c.BestPrice).ThenBy(c => c.Id),
                CatalogSort.PriceHigh => cards.OrderBy(c => c.BestPrice == null).ThenByDescending(c => c.BestPrice).ThenBy(c => c.Id),
                CatalogSort.Rating => cards.OrderByDescending(c => c.Rating).ThenByDescending(c => c.ReviewCount).ThenBy(c => c.Id),
                CatalogSort.Newest => cards.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id),
                _ => cards.OrderByDescending(c => c.ReviewCount).ThenByDescending(c => c.Rating).ThenBy(c => c.Id),
            };

            var total = await cards.CountAsync(ct);
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            if (query.Page > totalPages)
                query.Page = totalPages;

            var items = await cards.Skip((query.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct);

            return new CatalogViewModel
            {
                Query = query,
                Results = new PagedResult<GadgetCard> { Items = items, Page = query.Page, PageSize = PageSize, TotalCount = total },
                Categories = await GetCategoriesAsync(ct),
                Brands = await GetBrandsAsync(ct),
                CompareIds = compareIds,
            };
        }

        public async Task<IReadOnlyList<FacetCount>> GetCategoriesAsync(CancellationToken ct = default) =>
            await Published
                .GroupBy(p => p.Category)
                .OrderBy(g => g.Key) // order before projecting: EF can't translate members of a constructor projection
                .Select(g => new FacetCount(g.Key, g.Count()))
                .ToListAsync(ct);

        public async Task<IReadOnlyList<FacetCount>> GetBrandsAsync(CancellationToken ct = default) =>
            await Published
                .Where(p => p.Brand != null)
                .GroupBy(p => p.Brand!)
                .OrderBy(g => g.Key)
                .Select(g => new FacetCount(g.Key, g.Count()))
                .ToListAsync(ct);

        public async Task<HomeViewModel> GetHomeAsync(IReadOnlyList<int> compareIds, CancellationToken ct = default)
        {
            var featured = await ToCards(Published.Where(p => p.IsFeatured))
                .OrderByDescending(c => c.ReviewCount).ThenBy(c => c.Id)
                .Take(8).ToListAsync(ct);

            var latest = await ToCards(Published)
                .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
                .Take(8).ToListAsync(ct);

            return new HomeViewModel
            {
                Featured = featured,
                Latest = latest,
                Categories = await GetCategoriesAsync(ct),
                CompareIds = compareIds,
            };
        }

        /// <param name="includeUnpublished">True for signed-in admins previewing a draft.</param>
        public async Task<GadgetDetailViewModel?> GetDetailAsync(int id, IReadOnlyList<int> compareIds, bool includeUnpublished, CancellationToken ct = default)
        {
            var product = await _db.Products.AsNoTracking()
                .AsSplitQuery()
                .Include(p => p.Specs)
                .Include(p => p.Offers.Where(o => o.Store!.IsActive)).ThenInclude(o => o.Store)
                .FirstOrDefaultAsync(p => p.Id == id && (includeUnpublished || p.IsPublished), ct);

            if (product == null)
                return null;

            var related = await ToCards(Published.Where(p => p.Category == product.Category && p.Id != product.Id))
                .OrderByDescending(c => c.Rating).ThenByDescending(c => c.ReviewCount)
                .Take(4).ToListAsync(ct);

            var approved = _db.Reviews.AsNoTracking().Where(r => r.ProductId == id && r.Status == ReviewStatus.Approved);
            var reviewCount = await approved.CountAsync(ct);

            return new GadgetDetailViewModel
            {
                Product = product,
                Offers = SortOffers(product.Offers),
                SpecGroups = GroupSpecs(product.Specs),
                Related = related,
                CompareIds = compareIds,
                PriceHistory = await GetPriceHistoryAsync(product.Offers.Select(o => o.Id).ToList(), PriceHistoryDays, ct),
                ReviewCount = reviewCount,
                ReviewAverage = reviewCount == 0 ? 0 : (decimal)await approved.AverageAsync(r => (double)r.Rating, ct),
                Reviews = await approved.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(ReviewsShown).ToListAsync(ct),
            };
        }

        public const int PriceHistoryDays = 90;
        public const int ReviewsShown = 20;

        /// <summary>
        /// Daily lowest in-stock price across the given offers over the last <paramref name="days"/> days,
        /// replayed from the price history: each day takes every offer's latest state by the end of that day.
        /// </summary>
        public async Task<PriceHistoryViewModel> GetPriceHistoryAsync(IReadOnlyList<int> offerIds, int days, CancellationToken ct = default)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var windowStart = today.AddDays(1 - days);
            var windowStartUtc = windowStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            if (offerIds.Count == 0)
                return new PriceHistoryViewModel { WindowDays = days };

            var history = _db.PriceHistory.AsNoTracking().Where(h => offerIds.Contains(h.OfferId));

            // Each offer's state when the window opens, then every change inside it.
            var lastBefore = await history.Where(h => h.RecordedAt < windowStartUtc)
                .GroupBy(h => h.OfferId)
                .Select(g => g.Max(h => h.RecordedAt))
                .ToListAsync(ct);
            var openingTime = lastBefore.Count == 0 ? (DateTime?)null : lastBefore.Min();

            var events = await history
                .Where(h => h.RecordedAt >= (openingTime ?? windowStartUtc))
                .OrderBy(h => h.RecordedAt).ThenBy(h => h.Id)
                .Select(h => new { h.OfferId, h.Price, h.InStock, h.RecordedAt })
                .ToListAsync(ct);
            if (events.Count == 0)
                return new PriceHistoryViewModel { WindowDays = days };

            var firstDay = DateOnly.FromDateTime(events[0].RecordedAt);
            var start = firstDay < windowStart ? windowStart : firstDay;

            var state = new Dictionary<int, (decimal Price, bool InStock)>();
            var points = new List<PricePoint>();
            var next = 0;
            for (var day = start; day <= today; day = day.AddDays(1))
            {
                var dayEnd = day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                while (next < events.Count && events[next].RecordedAt < dayEnd)
                {
                    state[events[next].OfferId] = (events[next].Price, events[next].InStock);
                    next++;
                }
                var inStock = state.Values.Where(s => s.InStock).Select(s => (decimal?)s.Price);
                points.Add(new PricePoint(day, inStock.Min()));
            }

            return new PriceHistoryViewModel { WindowDays = days, Points = points };
        }

        public async Task<CompareViewModel> GetCompareAsync(IReadOnlyList<int> ids, CancellationToken ct = default)
        {
            if (ids.Count == 0)
                return new CompareViewModel();

            var loaded = await _db.Products.AsNoTracking()
                .AsSplitQuery()
                .Include(p => p.Specs)
                .Include(p => p.Offers.Where(o => o.Store!.IsActive)).ThenInclude(o => o.Store)
                .Where(p => p.IsPublished && ids.Contains(p.Id))
                .ToListAsync(ct);

            // Keep the order in which the visitor added them.
            var products = ids.Select(id => loaded.FirstOrDefault(p => p.Id == id)).OfType<Product>().ToList();

            var siteReviews = await _db.Reviews.AsNoTracking()
                .Where(r => ids.Contains(r.ProductId) && r.Status == ReviewStatus.Approved)
                .GroupBy(r => r.ProductId)
                .Select(g => new { ProductId = g.Key, Count = g.Count(), Sum = g.Sum(r => r.Rating) })
                .ToListAsync(ct);

            return new CompareViewModel
            {
                Products = products,
                Ratings = products.Select(p =>
                {
                    var site = siteReviews.FirstOrDefault(s => s.ProductId == p.Id);
                    return CombineRatings(p.Rating, p.ReviewCount, site?.Sum ?? 0, site?.Count ?? 0);
                }).ToList(),
                BestOffers = products.Select(p => SortOffers(p.Offers).FirstOrDefault(o => o.InStock)).ToList(),
                Rows = BuildCompareRows(products),
            };
        }

        /// <summary>Ids from the compare cookie that still exist and are published.</summary>
        public async Task<List<int>> FilterExistingAsync(IReadOnlyList<int> ids, CancellationToken ct = default)
        {
            if (ids.Count == 0)
                return new List<int>();
            var existing = await Published.Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct);
            return ids.Where(existing.Contains).ToList();
        }

        public static IReadOnlyList<Offer> SortOffers(IEnumerable<Offer> offers) =>
            offers.OrderByDescending(o => o.InStock).ThenBy(o => o.Price).ThenBy(o => o.Store?.Name).ToList();

        public static IReadOnlyList<SpecGroup> GroupSpecs(IEnumerable<ProductSpec> specs) =>
            specs.OrderBy(s => s.SortOrder)
                .GroupBy(s => s.Group, StringComparer.OrdinalIgnoreCase)
                .Select(g => new SpecGroup(g.First().Group, g.ToList()))
                .ToList();

        /// <summary>
        /// One row per distinct (group, name) across all products, in first-seen order,
        /// so specs line up even when products list them differently.
        /// </summary>
        public static IReadOnlyList<CompareRow> BuildCompareRows(IReadOnlyList<Product> products)
        {
            var keys = new List<(string Group, string Name)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var spec in products.SelectMany(p => p.Specs.OrderBy(s => s.SortOrder)))
            {
                if (seen.Add(spec.Group + "\u001f" + spec.Name))
                    keys.Add((spec.Group, spec.Name));
            }

            return keys
                .GroupBy(k => k.Group, StringComparer.OrdinalIgnoreCase)
                .SelectMany(g => g)
                .Select(k => new CompareRow
                {
                    Group = k.Group,
                    Name = k.Name,
                    Values = products.Select(p => p.Specs.FirstOrDefault(s =>
                        string.Equals(s.Group, k.Group, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(s.Name, k.Name, StringComparison.OrdinalIgnoreCase))?.Value).ToList(),
                })
                .ToList();
        }
    }
}
