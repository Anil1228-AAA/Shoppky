namespace Shoppky.Models
{
    /// <summary>The price of one gadget at one store. A gadget has at most one offer per store.</summary>
    public class Offer
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public Product? Product { get; set; }
        public int StoreId { get; set; }
        public Store? Store { get; set; }

        public decimal Price { get; set; }

        /// <summary>List price / MRP before discount, if the store shows one.</summary>
        public decimal? OriginalPrice { get; set; }

        /// <summary>Where "Buy" sends the visitor (affiliate link or product page). Absolute http(s) URL.</summary>
        public string Url { get; set; } = string.Empty;
        public bool InStock { get; set; } = true;
        public DateTime LastCheckedAt { get; set; } = DateTime.UtcNow;

        /// <summary>Outbound clicks through /go/{id}.</summary>
        public int ClickCount { get; set; }
    }
}
