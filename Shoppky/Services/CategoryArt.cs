namespace Shoppky.Services
{
    /// <summary>
    /// Illustrations and colour themes per category. Gadgets without a photo show their
    /// category's illustration (wwwroot/img/categories), and a broken photo falls back to it.
    /// </summary>
    public static class CategoryArt
    {
        private const string Default = "gadget";

        // Keyed by category slug; several common names share one illustration.
        private static readonly Dictionary<string, string> Themes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["smartphones"] = "smartphones",
            ["phones"] = "smartphones",
            ["mobiles"] = "smartphones",
            ["mobile-phones"] = "smartphones",
            ["laptops"] = "laptops",
            ["notebooks"] = "laptops",
            ["headphones"] = "headphones",
            ["earbuds"] = "headphones",
            ["audio"] = "headphones",
            ["wearables"] = "wearables",
            ["smartwatches"] = "wearables",
            ["watches"] = "wearables",
            ["accessories"] = "accessories",
            ["power-banks"] = "accessories",
            ["chargers"] = "accessories",
        };

        private static string Theme(string? category) =>
            category != null && Themes.TryGetValue(Slug.From(category), out var theme) ? theme : Default;

        /// <summary>App-relative path (~/...) of the category's illustration.</summary>
        public static string PathFor(string? category) => $"~/img/categories/{Theme(category)}.svg";

        /// <summary>CSS class carrying the category's accent colours, e.g. "cat-laptops".</summary>
        public static string ClassFor(string? category) => "cat-" + Theme(category);
    }
}
