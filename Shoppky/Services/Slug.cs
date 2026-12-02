using System.Globalization;
using System.Text;

namespace Shoppky.Services
{
    /// <summary>Builds URL slugs such as "sony-wh-1000xm5" for readable, SEO-friendly gadget URLs.</summary>
    public static class Slug
    {
        private const int MaxLength = 80;

        public static string From(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return "gadget";

            var normalized = text.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normalized.Length);
            var lastWasDash = true; // suppresses a leading dash

            foreach (var c in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                    continue; // strip accents: "é" -> "e"

                if (char.IsAsciiLetterOrDigit(c))
                {
                    sb.Append(char.ToLowerInvariant(c));
                    lastWasDash = false;
                }
                else if (!lastWasDash)
                {
                    sb.Append('-');
                    lastWasDash = true;
                }

                if (sb.Length >= MaxLength)
                    break;
            }

            var slug = sb.ToString().Trim('-');
            return slug.Length == 0 ? "gadget" : slug;
        }
    }
}
