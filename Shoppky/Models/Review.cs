namespace Shoppky.Models
{
    public enum ReviewStatus
    {
        Pending = 0,
        Approved = 1,
        Rejected = 2,
    }

    /// <summary>A visitor's review of a gadget. Shown on the site only after an admin approves it.</summary>
    public class Review
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public Product? Product { get; set; }

        public string AuthorName { get; set; } = string.Empty;

        /// <summary>Whole stars, 1–5.</summary>
        public int Rating { get; set; }
        public string? Title { get; set; }
        public string Body { get; set; } = string.Empty;

        public ReviewStatus Status { get; set; } = ReviewStatus.Pending;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ModeratedAt { get; set; }
    }
}
