namespace Shoppky.Models
{
    /// <summary>A retailer that sells gadgets (Amazon, Flipkart, Croma, ...).</summary>
    public class Store
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? WebsiteUrl { get; set; }

        /// <summary>Offers from inactive stores are hidden on the public site.</summary>
        public bool IsActive { get; set; } = true;

        public List<Offer> Offers { get; set; } = new();
    }
}
