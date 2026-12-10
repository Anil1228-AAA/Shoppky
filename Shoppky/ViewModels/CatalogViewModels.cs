using System.ComponentModel.DataAnnotations;
using Shoppky.Models;
using Shoppky.Services;

namespace Shoppky.ViewModels
{
    /// <summary>Summary of a gadget for cards and lists, with its lowest in-stock price.</summary>
    public class GadgetCard
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Brand { get; set; }
        public string Category { get; set; } = string.Empty;
        public string? Summary { get; set; }
        public string? ImageUrl { get; set; }

        /// <summary>Store ratings and approved site reviews combined, each counting once (0–5).</summary>
        public decimal Rating { get; set; }

        /// <summary>Store ratings plus approved site reviews.</summary>
        public int ReviewCount { get; set; }
        public DateTime CreatedAt { get; set; }

        /// <summary>Lowest in-stock price across active stores; null when no store has it in stock.</summary>
        public decimal? BestPrice { get; set; }

        /// <summary>Number of active stores listing this gadget.</summary>
        public int StoreCount { get; set; }

        public string Slug => Services.Slug.From(Name);
    }

    public static class CatalogSort
    {
        public const string Popular = "popular";
        public const string PriceLow = "price-asc";
        public const string PriceHigh = "price-desc";
        public const string Rating = "rating";
        public const string Newest = "newest";

        public static readonly IReadOnlyList<(string Value, string Label)> All = new[]
        {
            (Popular, "Most popular"),
            (PriceLow, "Price: low to high"),
            (PriceHigh, "Price: high to low"),
            (Rating, "Top rated"),
            (Newest, "Newest"),
        };

        public static string Normalize(string? sort) =>
            All.Any(s => s.Value == sort) ? sort! : Popular;
    }

    /// <summary>Query-string parameters of the gadget catalog.</summary>
    public class CatalogQuery
    {
        public string? Q { get; set; }
        public string? Category { get; set; }
        public string? Brand { get; set; }
        public decimal? MinPrice { get; set; }
        public decimal? MaxPrice { get; set; }
        public string? Sort { get; set; }
        public int Page { get; set; } = 1;

        /// <summary>Trims input and clamps values into a safe range.</summary>
        public CatalogQuery Normalize()
        {
            Q = Trim(Q, 100);
            Category = Trim(Category, 100);
            Brand = Trim(Brand, 100);
            if (MinPrice < 0) MinPrice = null;
            if (MaxPrice < 0) MaxPrice = null;
            if (MinPrice.HasValue && MaxPrice.HasValue && MinPrice > MaxPrice)
                (MinPrice, MaxPrice) = (MaxPrice, MinPrice);
            Sort = CatalogSort.Normalize(Sort);
            if (Page < 1) Page = 1;
            return this;
        }

        public bool HasFilters =>
            Q != null || Category != null || Brand != null || MinPrice.HasValue || MaxPrice.HasValue;

        /// <summary>Route values for building links that keep the current filters.</summary>
        public Dictionary<string, string?> ToRouteValues(int? page = null)
        {
            var values = new Dictionary<string, string?>();
            if (Q != null) values["q"] = Q;
            if (Category != null) values["category"] = Category;
            if (Brand != null) values["brand"] = Brand;
            if (MinPrice.HasValue) values["minPrice"] = MinPrice.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (MaxPrice.HasValue) values["maxPrice"] = MaxPrice.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (Sort != null && Sort != CatalogSort.Popular) values["sort"] = Sort;
            var p = page ?? Page;
            if (p > 1) values["page"] = p.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return values;
        }

        private static string? Trim(string? value, int max)
        {
            value = value?.Trim();
            if (string.IsNullOrEmpty(value)) return null;
            return value.Length > max ? value[..max] : value;
        }
    }

    public class PagedResult<T>
    {
        public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();
        public int Page { get; init; }
        public int PageSize { get; init; }
        public int TotalCount { get; init; }
        public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    }

    public record FacetCount(string Name, int Count);

    public class CatalogViewModel
    {
        public CatalogQuery Query { get; init; } = new();
        public PagedResult<GadgetCard> Results { get; init; } = new();
        public IReadOnlyList<FacetCount> Categories { get; init; } = Array.Empty<FacetCount>();
        public IReadOnlyList<FacetCount> Brands { get; init; } = Array.Empty<FacetCount>();
        public IReadOnlyList<int> CompareIds { get; init; } = Array.Empty<int>();
    }

    public class HomeViewModel
    {
        public IReadOnlyList<GadgetCard> Featured { get; init; } = Array.Empty<GadgetCard>();
        public IReadOnlyList<GadgetCard> Latest { get; init; } = Array.Empty<GadgetCard>();
        public IReadOnlyList<FacetCount> Categories { get; init; } = Array.Empty<FacetCount>();
        public IReadOnlyList<int> CompareIds { get; init; } = Array.Empty<int>();
    }

    public record SpecGroup(string Name, IReadOnlyList<ProductSpec> Specs);

    public class GadgetDetailViewModel
    {
        public Product Product { get; init; } = null!;

        /// <summary>Offers from active stores: in stock first, cheapest first.</summary>
        public IReadOnlyList<Offer> Offers { get; init; } = Array.Empty<Offer>();
        public IReadOnlyList<SpecGroup> SpecGroups { get; init; } = Array.Empty<SpecGroup>();
        public IReadOnlyList<GadgetCard> Related { get; init; } = Array.Empty<GadgetCard>();
        public IReadOnlyList<int> CompareIds { get; init; } = Array.Empty<int>();

        public PriceHistoryViewModel PriceHistory { get; init; } = new();

        /// <summary>Approved visitor reviews, newest first (at most <see cref="Services.CatalogService.ReviewsShown"/>).</summary>
        public IReadOnlyList<Review> Reviews { get; init; } = Array.Empty<Review>();
        public int ReviewCount { get; init; }
        public decimal ReviewAverage { get; init; }

        public ReviewFormModel ReviewForm { get; set; } = new();
        public PriceAlertFormModel AlertForm { get; set; } = new();
        public bool AlertsEnabled { get; set; }

        public Offer? BestOffer => Offers.FirstOrDefault(o => o.InStock);
        public string Slug => Services.Slug.From(Product.Name);
        public bool InCompare => CompareIds.Contains(Product.Id);
    }

    /// <summary>The lowest in-stock price across active stores at the end of one day (UTC).</summary>
    public record PricePoint(DateOnly Day, decimal? BestPrice);

    public class PriceHistoryViewModel
    {
        public int WindowDays { get; init; }

        /// <summary>One point per day, oldest first, from the first recorded price (or the window start) to today.</summary>
        public IReadOnlyList<PricePoint> Points { get; init; } = Array.Empty<PricePoint>();

        public decimal? Lowest => Points.Min(p => p.BestPrice);
        public decimal? Highest => Points.Max(p => p.BestPrice);

        /// <summary>Most recent day the price was at its lowest.</summary>
        public DateOnly? LowestOn => Lowest == null ? null : Points.Last(p => p.BestPrice == Lowest).Day;
        public decimal? Current => Points.Count == 0 ? null : Points[^1].BestPrice;

        /// <summary>Worth a chart: at least two days with a price.</summary>
        public bool HasChart => Points.Count(p => p.BestPrice != null) >= 2;
    }

    public class ReviewFormModel
    {
        [Required, Display(Name = "Your name"), StringLength(100)]
        public string AuthorName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Choose a rating."), Range(1, 5, ErrorMessage = "Choose a rating.")]
        public int Rating { get; set; }

        [Display(Name = "Title (optional)"), StringLength(150)]
        public string? Title { get; set; }

        [Required, Display(Name = "Your review"), StringLength(4000, MinimumLength = 20, ErrorMessage = "Write at least 20 characters (at most 4,000).")]
        public string Body { get; set; } = string.Empty;

        /// <summary>Hidden from people; bots that fill every field get caught by it.</summary>
        public string? Website { get; set; }
    }

    public enum AlertPageAction { Confirm, Cancel }

    public class AlertPageViewModel
    {
        public PriceAlert Alert { get; init; } = null!;
        public string Token { get; init; } = string.Empty;
        public AlertPageAction Action { get; init; }

        /// <summary>Set after the visitor pressed the button.</summary>
        public Services.AlertTokenResult? Result { get; init; }
    }

    public class PriceAlertFormModel
    {
        [Required, EmailAddress, StringLength(256), Display(Name = "Email")]
        public string Email { get; set; } = string.Empty;

        [Display(Name = "Alert me at or below"), Range(typeof(decimal), "1", "100000000", ParseLimitsInInvariantCulture = true, ErrorMessage = "Enter a target price.")]
        public decimal TargetPrice { get; set; }
    }

    public class CompareRow
    {
        public string Group { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;

        /// <summary>One value per compared product, in column order; null when that product lacks the spec.</summary>
        public IReadOnlyList<string?> Values { get; init; } = Array.Empty<string?>();
        public bool Differs => Values.Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1;
    }

    public class CompareViewModel
    {
        public IReadOnlyList<Product> Products { get; init; } = Array.Empty<Product>();

        /// <summary>Combined rating per product, in column order (same as on gadget cards).</summary>
        public IReadOnlyList<(decimal Rating, int Count)> Ratings { get; init; } = Array.Empty<(decimal, int)>();

        /// <summary>Best in-stock offer per product, in column order.</summary>
        public IReadOnlyList<Offer?> BestOffers { get; init; } = Array.Empty<Offer?>();
        public IReadOnlyList<CompareRow> Rows { get; init; } = Array.Empty<CompareRow>();
    }
}
