using System.Globalization;
using Microsoft.Extensions.Options;

namespace Shoppky.Services
{
    /// <summary>Bound from the "Site" configuration section.</summary>
    public class SiteOptions
    {
        public const string Section = "Site";

        public string Name { get; set; } = "Shoppky";
        public string Tagline { get; set; } = "Compare tech gadgets: specs and prices across stores.";

        /// <summary>Culture used to format prices; all offers are in this culture's currency.</summary>
        public string Culture { get; set; } = "en-IN";

        /// <summary>Public base URL (e.g. https://shoppky.example). Used for canonical links and the sitemap. Falls back to the request host.</summary>
        public string? BaseUrl { get; set; }

        /// <summary>Address visitors can write to, e.g. to have their review or alert removed. Shown on the privacy page.</summary>
        public string? ContactEmail { get; set; }
    }

    /// <summary>Formats prices in the site's currency. Injected into views as <c>Prices</c>.</summary>
    public class PriceFormatter
    {
        private readonly CultureInfo _culture;

        public PriceFormatter(IOptions<SiteOptions> options)
        {
            _culture = CultureInfo.GetCultureInfo(options.Value.Culture);
        }

        public string CurrencySymbol => _culture.NumberFormat.CurrencySymbol;

        /// <summary>ISO 4217 code, e.g. INR.</summary>
        public string CurrencyCode => new RegionInfo(_culture.Name).ISOCurrencySymbol;

        public string Format(decimal price) =>
            price % 1 == 0 ? price.ToString("C0", _culture) : price.ToString("C2", _culture);

        public string Format(decimal? price) => price.HasValue ? Format(price.Value) : "—";
    }
}
