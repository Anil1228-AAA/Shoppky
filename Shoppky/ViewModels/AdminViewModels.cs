using System.ComponentModel.DataAnnotations;
using Shoppky.Models;
using Shoppky.Services;

namespace Shoppky.ViewModels
{
    public class LoginViewModel
    {
        [Required, StringLength(100)]
        public string Username { get; set; } = string.Empty;

        [Required, DataType(DataType.Password), StringLength(256)]
        public string Password { get; set; } = string.Empty;

        public string? ReturnUrl { get; set; }
    }

    public class DashboardViewModel
    {
        public int TotalProducts { get; init; }
        public int PublishedProducts { get; init; }
        public int TotalOffers { get; init; }
        public int ActiveStores { get; init; }
        public int TotalClicks { get; init; }
        public int PendingReviews { get; init; }
        public int ActiveAlerts { get; init; }

        /// <summary>Published gadgets with no in-stock offer: visitors can't buy them anywhere.</summary>
        public IReadOnlyList<Product> WithoutOffers { get; init; } = Array.Empty<Product>();

        /// <summary>Offers not checked recently; their prices may be out of date.</summary>
        public IReadOnlyList<Offer> StaleOffers { get; init; } = Array.Empty<Offer>();
        public IReadOnlyList<Offer> TopClicked { get; init; } = Array.Empty<Offer>();
        public int StaleAfterDays { get; init; }
    }

    public class ProductEditModel
    {
        public int Id { get; set; }

        [Required, StringLength(200)]
        public string Name { get; set; } = string.Empty;

        [StringLength(100)]
        public string? Brand { get; set; }

        [Required, StringLength(100)]
        public string Category { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Summary { get; set; }

        [StringLength(20000)]
        public string? Description { get; set; }

        [Display(Name = "Image URL"), StringLength(2048), ImageLocation]
        public string? ImageUrl { get; set; }

        [Display(Name = "Store rating"), Range(0, 5)]
        public decimal Rating { get; set; }

        [Display(Name = "Store review count"), Range(0, int.MaxValue)]
        public int ReviewCount { get; set; }

        [Display(Name = "Published")]
        public bool IsPublished { get; set; } = true;

        [Display(Name = "Featured on home page")]
        public bool IsFeatured { get; set; }

        [Display(Name = "Specifications"), StringLength(50000)]
        public string? SpecsText { get; set; }

        public static ProductEditModel From(Product p) => new()
        {
            Id = p.Id,
            Name = p.Name,
            Brand = p.Brand,
            Category = p.Category,
            Summary = p.Summary,
            Description = p.Description,
            ImageUrl = p.ImageUrl,
            Rating = p.Rating,
            ReviewCount = p.ReviewCount,
            IsPublished = p.IsPublished,
            IsFeatured = p.IsFeatured,
            SpecsText = SpecText.Format(p.Specs),
        };

        public void ApplyTo(Product p)
        {
            p.Name = Name.Trim();
            p.Brand = string.IsNullOrWhiteSpace(Brand) ? null : Brand.Trim();
            p.Category = Category.Trim();
            p.Summary = string.IsNullOrWhiteSpace(Summary) ? null : Summary.Trim();
            p.Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
            p.ImageUrl = string.IsNullOrWhiteSpace(ImageUrl) ? null : ImageUrl.Trim();
            p.Rating = Rating;
            p.ReviewCount = ReviewCount;
            p.IsPublished = IsPublished;
            p.IsFeatured = IsFeatured;
            p.UpdatedAt = DateTime.UtcNow;
        }
    }

    public class ProductEditViewModel
    {
        public ProductEditModel Form { get; init; } = new();

        /// <summary>Existing offers (edit mode only).</summary>
        public IReadOnlyList<Offer> Offers { get; init; } = Array.Empty<Offer>();
        public IReadOnlyList<Store> Stores { get; init; } = Array.Empty<Store>();
        public IReadOnlyList<string> KnownCategories { get; init; } = Array.Empty<string>();
        public OfferEditModel NewOffer { get; init; } = new();
        public bool IsNew => Form.Id == 0;
    }

    public class OfferEditModel
    {
        public int Id { get; set; }
        public int ProductId { get; set; }

        [Display(Name = "Store"), Range(1, int.MaxValue, ErrorMessage = "Choose a store.")]
        public int StoreId { get; set; }

        [Range(typeof(decimal), "0.01", "100000000", ParseLimitsInInvariantCulture = true)]
        public decimal Price { get; set; }

        [Display(Name = "MRP / list price"), Range(typeof(decimal), "0.01", "100000000", ParseLimitsInInvariantCulture = true)]
        public decimal? OriginalPrice { get; set; }

        [Required, Display(Name = "Buy URL"), StringLength(2048), HttpUrl]
        public string Url { get; set; } = string.Empty;

        [Display(Name = "In stock")]
        public bool InStock { get; set; } = true;
    }

    public class StoreEditModel
    {
        public int Id { get; set; }

        [Required, StringLength(100)]
        public string Name { get; set; } = string.Empty;

        [Display(Name = "Website"), StringLength(2048), HttpUrl]
        public string? WebsiteUrl { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;
    }

    public class StoreListItem
    {
        public Store Store { get; init; } = null!;
        public int OfferCount { get; init; }
    }

    public class StoresViewModel
    {
        public IReadOnlyList<StoreListItem> Stores { get; init; } = Array.Empty<StoreListItem>();
        public StoreEditModel NewStore { get; init; } = new();
    }

    public class AdminReviewsViewModel
    {
        public ReviewStatus Status { get; init; }
        public PagedResult<Review> Reviews { get; init; } = new();
        public IReadOnlyDictionary<ReviewStatus, int> Counts { get; init; } = new Dictionary<ReviewStatus, int>();
        public int CountOf(ReviewStatus status) => Counts.TryGetValue(status, out var n) ? n : 0;
    }

    public class PriceImportViewModel
    {
        public OfferImportResult? Result { get; init; }
        public string? FileName { get; init; }
    }

    public class AdminUserCreateModel
    {
        [Required, StringLength(100, MinimumLength = 3)]
        [RegularExpression(@"^[A-Za-z0-9._-]+$", ErrorMessage = "Use letters, digits, dot, dash or underscore.")]
        public string Username { get; set; } = string.Empty;

        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Display(Name = "Full name"), StringLength(200)]
        public string? FullName { get; set; }

        [Required, DataType(DataType.Password), StringLength(256, MinimumLength = AdminPasswordHasher.MinPasswordLength)]
        public string Password { get; set; } = string.Empty;

        [Display(Name = "Confirm password"), DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    public class ChangePasswordModel
    {
        [Required, Display(Name = "Current password"), DataType(DataType.Password)]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required, Display(Name = "New password"), DataType(DataType.Password), StringLength(256, MinimumLength = AdminPasswordHasher.MinPasswordLength)]
        public string NewPassword { get; set; } = string.Empty;

        [Display(Name = "Confirm new password"), DataType(DataType.Password), Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
