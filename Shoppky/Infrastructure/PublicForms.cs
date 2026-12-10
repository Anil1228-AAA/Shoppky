namespace Shoppky.Infrastructure
{
    /// <summary>Forms that anonymous visitors can post (reviews, price alerts).</summary>
    public static class PublicForms
    {
        /// <summary>Rate-limit policy: a few submissions per IP address per window, to slow down spam.</summary>
        public const string RateLimitPolicy = "public-forms";
    }
}
