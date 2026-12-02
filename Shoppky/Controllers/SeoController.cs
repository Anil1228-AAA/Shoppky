using System.Globalization;
using System.Text;
using System.Xml;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shoppky.Data;
using Shoppky.Services;

namespace Shoppky.Controllers
{
    public class SeoController : Controller
    {
        private const int MaxUrls = 50000; // sitemap protocol limit

        private readonly ShoppkyDbContext _db;
        private readonly SiteOptions _site;

        public SeoController(ShoppkyDbContext db, IOptions<SiteOptions> site)
        {
            _db = db;
            _site = site.Value;
        }

        private string BaseUrl => (_site.BaseUrl ?? $"{Request.Scheme}://{Request.Host}").TrimEnd('/');

        [HttpGet("robots.txt")]
        [ResponseCache(Duration = 3600)]
        public ContentResult Robots()
        {
            var text = new StringBuilder()
                .AppendLine("User-agent: *")
                .AppendLine("Disallow: /admin")
                .AppendLine("Disallow: /go/")
                .AppendLine("Disallow: /compare")
                .AppendLine($"Sitemap: {BaseUrl}/sitemap.xml")
                .ToString();
            return Content(text, "text/plain", Encoding.UTF8);
        }

        [HttpGet("sitemap.xml")]
        [ResponseCache(Duration = 3600)]
        public async Task<IActionResult> Sitemap(CancellationToken ct)
        {
            var products = await _db.Products.AsNoTracking()
                .Where(p => p.IsPublished)
                .OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.Name, p.UpdatedAt })
                .Take(MaxUrls - 2)
                .ToListAsync(ct);

            var baseUrl = BaseUrl;
            var sb = new StringBuilder();
            using (var xml = XmlWriter.Create(sb, new XmlWriterSettings { Indent = true, Async = false }))
            {
                xml.WriteStartDocument();
                xml.WriteStartElement("urlset", "http://www.sitemaps.org/schemas/sitemap/0.9");
                WriteUrl(xml, baseUrl + "/", null);
                WriteUrl(xml, baseUrl + "/gadgets", null);
                foreach (var p in products)
                    WriteUrl(xml, $"{baseUrl}/gadgets/{p.Id}/{Slug.From(p.Name)}", p.UpdatedAt);
                xml.WriteEndElement();
                xml.WriteEndDocument();
            }

            // StringBuilder output declares utf-16; serve it as utf-8.
            var body = sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"");
            return Content(body, "application/xml", Encoding.UTF8);
        }

        private static void WriteUrl(XmlWriter xml, string loc, DateTime? lastModified)
        {
            xml.WriteStartElement("url");
            xml.WriteElementString("loc", loc);
            if (lastModified.HasValue)
                xml.WriteElementString("lastmod", lastModified.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            xml.WriteEndElement();
        }
    }
}
