namespace Shoppky.Models
{
    /// <summary>
    /// One recorded state of an offer: written automatically whenever an offer is added or its
    /// price or stock changes (see <c>ShoppkyDbContext.RecordPriceHistory</c>).
    /// </summary>
    public class PriceHistoryEntry
    {
        public long Id { get; set; }
        public int OfferId { get; set; }
        public Offer? Offer { get; set; }

        public decimal Price { get; set; }
        public bool InStock { get; set; }
        public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
    }
}
