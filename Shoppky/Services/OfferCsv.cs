using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Shoppky.Data;
using Shoppky.Models;

namespace Shoppky.Services
{
    public class OfferImportResult
    {
        public List<string> Errors { get; } = new();
        public int Added { get; set; }
        public int Updated { get; set; }
        public int Unchanged { get; set; }
        public bool Succeeded => Errors.Count == 0;
    }

    /// <summary>
    /// Bulk price updates as CSV: export every offer, edit prices in a spreadsheet, import it back.
    /// Columns: product_id, product_name, store, price, mrp, in_stock, url. product_name is only
    /// there to help people reading the file and is ignored on import.
    /// </summary>
    public class OfferCsv
    {
        public const int MaxRows = 10000;
        public const long MaxBytes = 5 * 1024 * 1024;
        private const int MaxErrorsShown = 50;

        private static readonly string[] Columns = { "product_id", "product_name", "store", "price", "mrp", "in_stock", "url" };
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private readonly ShoppkyDbContext _db;

        public OfferCsv(ShoppkyDbContext db)
        {
            _db = db;
        }

        public async Task<byte[]> ExportAsync(CancellationToken ct)
        {
            var rows = await _db.Offers.AsNoTracking()
                .OrderBy(o => o.Product!.Name).ThenBy(o => o.Store!.Name)
                .Select(o => new { o.ProductId, Product = o.Product!.Name, Store = o.Store!.Name, o.Price, o.OriginalPrice, o.InStock, o.Url })
                .ToListAsync(ct);

            var sb = new StringBuilder();
            sb.AppendLine(string.Join(',', Columns));
            foreach (var r in rows)
            {
                sb.AppendLine(string.Join(',',
                    r.ProductId.ToString(Inv),
                    Csv.Escape(r.Product),
                    Csv.Escape(r.Store),
                    r.Price.ToString("0.##", Inv),
                    r.OriginalPrice?.ToString("0.##", Inv) ?? "",
                    r.InStock ? "yes" : "no",
                    Csv.Escape(r.Url)));
            }

            // A byte-order mark makes Excel open the file as UTF-8.
            return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        }

        /// <summary>
        /// Validates every row first and changes nothing if any row is wrong. Each imported row
        /// counts as a price check, so its offer's "last checked" date becomes now.
        /// </summary>
        public async Task<OfferImportResult> ImportAsync(Stream stream, CancellationToken ct)
        {
            var result = new OfferImportResult();

            List<List<string>> records;
            using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            {
                try
                {
                    records = Csv.Parse(await reader.ReadToEndAsync(ct), MaxRows + 1);
                }
                catch (FormatException ex)
                {
                    result.Errors.Add(ex.Message);
                    return result;
                }
            }

            if (records.Count == 0)
            {
                result.Errors.Add("The file is empty.");
                return result;
            }
            if (records.Count > MaxRows + 1)
            {
                result.Errors.Add($"The file has more than {MaxRows:N0} rows. Split it into smaller files.");
                return result;
            }

            var header = records[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
            int Col(string name) => header.IndexOf(name);
            var missing = new[] { "product_id", "store", "price" }.Where(c => Col(c) < 0).ToList();
            if (missing.Count > 0)
            {
                result.Errors.Add($"Missing column(s): {string.Join(", ", missing)}. Export the current prices to get a file with the right columns.");
                return result;
            }

            var stores = await _db.Stores.ToDictionaryAsync(s => s.Name.ToLowerInvariant(), ct);
            var productIds = (await _db.Products.Select(p => p.Id).ToListAsync(ct)).ToHashSet();
            var offers = await _db.Offers.ToDictionaryAsync(o => (o.ProductId, o.StoreId), ct);
            var seen = new HashSet<(int, int)>();
            var now = DateTime.UtcNow;

            for (var i = 1; i < records.Count; i++)
            {
                var record = records[i];
                if (record.All(string.IsNullOrWhiteSpace))
                    continue;

                var line = i + 1;
                string Get(string name)
                {
                    var c = Col(name);
                    return c >= 0 && c < record.Count ? record[c].Trim() : "";
                }
                void Fail(string message)
                {
                    if (result.Errors.Count < MaxErrorsShown)
                        result.Errors.Add($"Line {line}: {message}");
                    else if (result.Errors.Count == MaxErrorsShown)
                        result.Errors.Add("More errors not shown. Fix the ones above and import again.");
                }

                if (!int.TryParse(Get("product_id"), NumberStyles.None, Inv, out var productId) || !productIds.Contains(productId))
                {
                    Fail($"no gadget with id '{Get("product_id")}'.");
                    continue;
                }
                var storeName = Csv.Unprotect(Get("store"));
                if (!stores.TryGetValue(storeName.ToLowerInvariant(), out var store))
                {
                    Fail($"no store named '{storeName}'. Add it on the Stores page first.");
                    continue;
                }
                if (!seen.Add((productId, store.Id)))
                {
                    Fail($"gadget {productId} at {store.Name} appears more than once.");
                    continue;
                }
                if (!TryPrice(Get("price"), out var price) || price is null)
                {
                    Fail($"price '{Get("price")}' must be a number between 0.01 and 100000000.");
                    continue;
                }
                decimal? mrp = null;
                if (Get("mrp") != "" && (!TryPrice(Get("mrp"), out mrp) || mrp < price))
                {
                    Fail($"mrp '{Get("mrp")}' must be a number no lower than the price, or empty.");
                    continue;
                }
                bool? inStock = Get("in_stock").ToLowerInvariant() switch
                {
                    "" or "yes" or "y" or "true" or "1" => true,
                    "no" or "n" or "false" or "0" => false,
                    _ => null,
                };
                if (inStock == null)
                {
                    Fail($"in_stock '{Get("in_stock")}' must be yes or no.");
                    continue;
                }

                var url = Csv.Unprotect(Get("url"));
                offers.TryGetValue((productId, store.Id), out var offer);
                if (url != "" && (url.Length > 2048 || !HttpUrlAttribute.IsHttpUrl(url)))
                {
                    Fail("url must be a full http:// or https:// link.");
                    continue;
                }
                if (offer == null && url == "")
                {
                    Fail($"gadget {productId} has no offer at {store.Name} yet, so a url is required.");
                    continue;
                }

                if (offer == null)
                {
                    offer = new Offer { ProductId = productId, StoreId = store.Id };
                    _db.Offers.Add(offer);
                    result.Added++;
                }
                else if (offer.Price != price || offer.OriginalPrice != mrp || offer.InStock != inStock || (url != "" && offer.Url != url))
                {
                    result.Updated++;
                }
                else
                {
                    result.Unchanged++;
                }

                offer.Price = price.Value;
                offer.OriginalPrice = mrp;
                offer.InStock = inStock.Value;
                if (url != "")
                    offer.Url = url;
                offer.LastCheckedAt = now;
            }

            if (!result.Succeeded)
            {
                _db.ChangeTracker.Clear();
                return result;
            }

            await _db.SaveChangesAsync(ct);
            return result;
        }

        private static bool TryPrice(string text, out decimal? value)
        {
            value = null;
            if (!decimal.TryParse(text, NumberStyles.Number, Inv, out var d) || d < 0.01m || d > 100000000m)
                return false;
            value = Math.Round(d, 2);
            return true;
        }
    }

    /// <summary>Minimal RFC 4180 CSV: comma-separated, fields optionally in double quotes ("" = a quote).</summary>
    public static class Csv
    {
        public static List<List<string>> Parse(string text, int maxRecords)
        {
            var records = new List<List<string>>();
            var record = new List<string>();
            var field = new StringBuilder();
            var inQuotes = false;
            var line = 1;

            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else
                    {
                        if (c == '\n') line++;
                        field.Append(c);
                    }
                }
                else if (c == '"' && field.Length == 0)
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    record.Add(field.ToString());
                    field.Clear();
                }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    record.Add(field.ToString());
                    field.Clear();
                    records.Add(record);
                    record = new List<string>();
                    line++;
                    if (records.Count > maxRecords)
                        return records;
                }
                else
                {
                    field.Append(c);
                }
            }

            if (inQuotes)
                throw new FormatException($"Line {line}: a quoted field is never closed.");
            if (field.Length > 0 || record.Count > 0)
            {
                record.Add(field.ToString());
                records.Add(record);
            }
            return records;
        }

        /// <summary>
        /// Quotes a field when needed, and prefixes text that a spreadsheet would run as a formula
        /// (starting with = + - @) with an apostrophe.
        /// </summary>
        public static string Escape(string? value)
        {
            value ??= "";
            if (value.Length > 0 && "=+-@\t\r".Contains(value[0]))
                value = "'" + value;
            return value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0
                ? "\"" + value.Replace("\"", "\"\"") + "\""
                : value;
        }

        /// <summary>Removes the apostrophe <see cref="Escape"/> added in front of formula-like text.</summary>
        public static string Unprotect(string value) =>
            value.Length > 1 && value[0] == '\'' && "=+-@\t\r".Contains(value[1]) ? value[1..] : value;
    }
}
