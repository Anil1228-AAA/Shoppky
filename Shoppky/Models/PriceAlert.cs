namespace Shoppky.Models
{
    /// <summary>
    /// "Email me when this gadget drops to my price." The visitor confirms by email first
    /// (double opt-in), and the alert is sent once, then it ends.
    /// </summary>
    public class PriceAlert
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public Product? Product { get; set; }

        public string Email { get; set; } = string.Empty;
        public decimal TargetPrice { get; set; }

        /// <summary>Random secret in the confirm and unsubscribe links.</summary>
        public string Token { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ConfirmedAt { get; set; }
        public DateTime? NotifiedAt { get; set; }
        public DateTime? CancelledAt { get; set; }

        public bool IsPending => ConfirmedAt == null && CancelledAt == null;
        public bool IsActive => ConfirmedAt != null && NotifiedAt == null && CancelledAt == null;
    }
}
