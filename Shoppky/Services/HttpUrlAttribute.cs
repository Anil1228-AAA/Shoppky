using System.ComponentModel.DataAnnotations;

namespace Shoppky.Services
{
    /// <summary>
    /// Accepts only absolute http:// or https:// URLs. Values are rendered into href/src
    /// attributes, so schemes like javascript: or data: must be rejected.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
    public sealed class HttpUrlAttribute : ValidationAttribute
    {
        public HttpUrlAttribute() : base("{0} must be a full http:// or https:// URL.") { }

        public override bool IsValid(object? value)
        {
            if (value is null || value is string { Length: 0 })
                return true; // use [Required] for mandatory fields
            return value is string s && IsHttpUrl(s);
        }

        public static bool IsHttpUrl(string? value) =>
            Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && !string.IsNullOrEmpty(uri.Host);
    }
}
