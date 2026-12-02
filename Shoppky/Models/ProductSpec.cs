namespace Shoppky.Models
{
    /// <summary>One specification line, e.g. Display / Size / 6.1 inches.</summary>
    public class ProductSpec
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public Product? Product { get; set; }

        /// <summary>Section heading, e.g. "Display", "Battery". Defaults to "General".</summary>
        public string Group { get; set; } = SpecGroups.Default;
        public string Name { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public int SortOrder { get; set; }
    }

    public static class SpecGroups
    {
        public const string Default = "General";
    }
}
