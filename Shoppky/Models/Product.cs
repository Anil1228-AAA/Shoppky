namespace Shoppky.Models
{
    /// <summary>A tech gadget listed on the site.</summary>
    public class Product
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Brand { get; set; }
        public string Category { get; set; } = string.Empty;

        /// <summary>One-line pitch shown on cards and in meta descriptions.</summary>
        public string? Summary { get; set; }
        public string? Description { get; set; }
        public string? ImageUrl { get; set; }

        /// <summary>Average rating, 0–5.</summary>
        public decimal Rating { get; set; }
        public int ReviewCount { get; set; }

        /// <summary>Unpublished gadgets are visible only in the admin panel.</summary>
        public bool IsPublished { get; set; } = true;
        public bool IsFeatured { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public List<ProductSpec> Specs { get; set; } = new();
        public List<Offer> Offers { get; set; } = new();
    }
}
