using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shoppky.Data;
using Shoppky.Models;
using Shoppky.Services;
using Shoppky.ViewModels;

namespace Shoppky.Controllers.Admin
{
    /// <summary>Gadgets, their specifications and their store offers.</summary>
    public class AdminProductsController : AdminControllerBase
    {
        private const int PageSize = 20;

        /// <summary>Whole-request cap for the gadget form (image plus text fields). The image itself is limited by Uploads:MaxImageBytes.</summary>
        private const long FormRequestLimit = 12 * 1024 * 1024;

        private readonly ShoppkyDbContext _db;
        private readonly ImageStore _images;
        private readonly ILogger<AdminProductsController> _logger;

        public AdminProductsController(ShoppkyDbContext db, ImageStore images, ILogger<AdminProductsController> logger)
        {
            _db = db;
            _images = images;
            _logger = logger;
        }

        // ============ LIST ============

        [HttpGet("admin/products")]
        public async Task<IActionResult> Index(string? q, int page = 1, CancellationToken ct = default)
        {
            q = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
            var query = _db.Products.AsNoTracking();
            if (q != null)
            {
                // Case-insensitive on every provider (the in-memory one compares ordinally).
                var term = q.ToLower();
                query = query.Where(p => p.Name.ToLower().Contains(term)
                    || (p.Brand != null && p.Brand.ToLower().Contains(term))
                    || p.Category.ToLower().Contains(term));
            }

            var total = await query.CountAsync(ct);
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            page = Math.Clamp(page, 1, totalPages);

            var rows = await query
                .OrderByDescending(p => p.UpdatedAt).ThenBy(p => p.Id)
                .Skip((page - 1) * PageSize).Take(PageSize)
                .Select(p => new AdminProductRow
                {
                    Id = p.Id,
                    Name = p.Name,
                    Brand = p.Brand,
                    Category = p.Category,
                    IsPublished = p.IsPublished,
                    IsFeatured = p.IsFeatured,
                    OfferCount = p.Offers.Count,
                    BestPrice = p.Offers.Where(o => o.InStock && o.Store!.IsActive).Min(o => (decimal?)o.Price),
                    UpdatedAt = p.UpdatedAt,
                })
                .ToListAsync(ct);

            ViewBag.Query = q;
            return View(new PagedResult<AdminProductRow> { Items = rows, Page = page, PageSize = PageSize, TotalCount = total });
        }

        // ============ CREATE ============

        [HttpGet("admin/products/new")]
        public async Task<IActionResult> Create(CancellationToken ct) =>
            View("Edit", await BuildEditViewAsync(new ProductEditModel(), null, null, ct));

        [HttpPost("admin/products/new")]
        [RequestSizeLimit(FormRequestLimit), RequestFormLimits(MultipartBodyLengthLimit = FormRequestLimit)]
        public async Task<IActionResult> Create([Bind(Prefix = "Form")] ProductEditModel form, IFormFile? imageFile, CancellationToken ct)
        {
            var specs = ParseSpecs(form);
            if (!ModelState.IsValid || !await ApplyUploadAsync(form, imageFile, ct))
                return View("Edit", await BuildEditViewAsync(form, null, null, ct));

            var product = new Product { CreatedAt = DateTime.UtcNow };
            form.ApplyTo(product);
            product.Specs = specs;
            _db.Products.Add(product);
            await _db.SaveChangesAsync(ct);

            _logger.LogInformation("Admin {Actor} created product {ProductId}", User.Identity?.Name, product.Id);
            Success($"'{product.Name}' created. Now add the stores that sell it.");
            return RedirectToAction(nameof(Edit), new { id = product.Id });
        }

        // ============ EDIT ============

        [HttpGet("admin/products/{id:int}")]
        public async Task<IActionResult> Edit(int id, CancellationToken ct)
        {
            var product = await _db.Products.AsNoTracking().Include(p => p.Specs).FirstOrDefaultAsync(p => p.Id == id, ct);
            if (product == null)
                return NotFound();

            return View(await BuildEditViewAsync(ProductEditModel.From(product), id, null, ct));
        }

        [HttpPost("admin/products/{id:int}")]
        [RequestSizeLimit(FormRequestLimit), RequestFormLimits(MultipartBodyLengthLimit = FormRequestLimit)]
        public async Task<IActionResult> Edit(int id, [Bind(Prefix = "Form")] ProductEditModel form, IFormFile? imageFile, CancellationToken ct)
        {
            form.Id = id;
            var product = await _db.Products.Include(p => p.Specs).FirstOrDefaultAsync(p => p.Id == id, ct);
            if (product == null)
                return NotFound();

            var specs = ParseSpecs(form);
            if (!ModelState.IsValid || !await ApplyUploadAsync(form, imageFile, ct))
                return View(await BuildEditViewAsync(form, id, null, ct));

            var oldImage = product.ImageUrl;
            form.ApplyTo(product);
            _db.ProductSpecs.RemoveRange(product.Specs);
            product.Specs = specs;
            await _db.SaveChangesAsync(ct);

            if (oldImage != product.ImageUrl)
                _images.Delete(oldImage); // only removes files uploaded here, never external URLs

            _logger.LogInformation("Admin {Actor} updated product {ProductId}", User.Identity?.Name, id);
            Success($"'{product.Name}' saved.");
            return RedirectToAction(nameof(Edit), new { id });
        }

        [HttpPost("admin/products/{id:int}/delete")]
        public async Task<IActionResult> Delete(int id, CancellationToken ct)
        {
            var product = await _db.Products.FindAsync(new object[] { id }, ct);
            if (product == null)
                return NotFound();

            _db.Products.Remove(product); // specs, offers, price history, reviews and alerts cascade
            await _db.SaveChangesAsync(ct);
            _images.Delete(product.ImageUrl);

            _logger.LogInformation("Admin {Actor} deleted product {ProductId} ({Name})", User.Identity?.Name, id, product.Name);
            Success($"'{product.Name}' deleted.");
            return RedirectToAction(nameof(Index));
        }

        // ============ OFFERS ============

        [HttpPost("admin/products/{id:int}/offers")]
        public async Task<IActionResult> AddOffer(int id, [Bind(Prefix = "NewOffer")] OfferEditModel offer, CancellationToken ct)
        {
            var product = await _db.Products.AsNoTracking().Include(p => p.Specs).FirstOrDefaultAsync(p => p.Id == id, ct);
            if (product == null)
                return NotFound();

            ValidateOfferPrices(offer, "NewOffer.");
            if (offer.StoreId > 0 && !await _db.Stores.AnyAsync(s => s.Id == offer.StoreId, ct))
                ModelState.AddModelError("NewOffer.StoreId", "Choose a store.");
            if (await _db.Offers.AnyAsync(o => o.ProductId == id && o.StoreId == offer.StoreId, ct))
                ModelState.AddModelError("NewOffer.StoreId", "This gadget already has an offer from that store. Edit it below instead.");

            if (!ModelState.IsValid)
                return View(nameof(Edit), await BuildEditViewAsync(ProductEditModel.From(product), id, offer, ct));

            _db.Offers.Add(new Offer
            {
                ProductId = id,
                StoreId = offer.StoreId,
                Price = offer.Price,
                OriginalPrice = offer.OriginalPrice,
                Url = offer.Url.Trim(),
                InStock = offer.InStock,
                LastCheckedAt = DateTime.UtcNow,
            });
            await TouchProductAsync(id, ct);

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(ex, "Could not add offer for product {ProductId}", id);
                Error("Could not add the offer. It may already exist for that store.");
                return RedirectToAction(nameof(Edit), new { id });
            }

            Success("Offer added.");
            return RedirectToAction(nameof(Edit), new { id });
        }

        /// <summary>Updates price, link and stock. Saving also marks the price as checked today.</summary>
        [HttpPost("admin/offers/{offerId:int}")]
        public async Task<IActionResult> UpdateOffer(int offerId, OfferEditModel model, CancellationToken ct)
        {
            var offer = await _db.Offers.FindAsync(new object[] { offerId }, ct);
            if (offer == null)
                return NotFound();

            // Store can't be changed on an existing offer.
            ModelState.Remove(nameof(OfferEditModel.StoreId));
            ValidateOfferPrices(model, string.Empty);
            if (!ModelState.IsValid)
            {
                Error("Offer not saved: " + string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)));
                return RedirectToAction(nameof(Edit), new { id = offer.ProductId });
            }

            offer.Price = model.Price;
            offer.OriginalPrice = model.OriginalPrice;
            offer.Url = model.Url.Trim();
            offer.InStock = model.InStock;
            offer.LastCheckedAt = DateTime.UtcNow;
            await TouchProductAsync(offer.ProductId, ct);
            await _db.SaveChangesAsync(ct);

            Success("Offer updated.");
            return RedirectToAction(nameof(Edit), new { id = offer.ProductId });
        }

        [HttpPost("admin/offers/{offerId:int}/delete")]
        public async Task<IActionResult> DeleteOffer(int offerId, CancellationToken ct)
        {
            var offer = await _db.Offers.FindAsync(new object[] { offerId }, ct);
            if (offer == null)
                return NotFound();

            _db.Offers.Remove(offer);
            await TouchProductAsync(offer.ProductId, ct);
            await _db.SaveChangesAsync(ct);

            Success("Offer removed.");
            return RedirectToAction(nameof(Edit), new { id = offer.ProductId });
        }

        // ============ HELPERS ============

        private List<ProductSpec> ParseSpecs(ProductEditModel form)
        {
            var result = SpecText.Parse(form.SpecsText);
            foreach (var error in result.Errors)
                ModelState.AddModelError("Form.SpecsText", error);
            return result.Specs;
        }

        /// <summary>Saves an uploaded image and points the form at it. False (with a model error) when the file is rejected.</summary>
        private async Task<bool> ApplyUploadAsync(ProductEditModel form, IFormFile? imageFile, CancellationToken ct)
        {
            if (imageFile == null || imageFile.Length == 0)
                return true;

            var (path, error) = await _images.SaveAsync(imageFile, ct);
            if (error != null)
            {
                ModelState.AddModelError("imageFile", error);
                return false;
            }

            _logger.LogInformation("Admin {Actor} uploaded image {Path}", User.Identity?.Name, path);
            form.ImageUrl = path;
            return true;
        }

        private void ValidateOfferPrices(OfferEditModel offer, string prefix)
        {
            if (offer.OriginalPrice.HasValue && offer.OriginalPrice < offer.Price)
                ModelState.AddModelError(prefix + nameof(OfferEditModel.OriginalPrice), "MRP can't be lower than the price.");
        }

        private async Task TouchProductAsync(int productId, CancellationToken ct)
        {
            var product = await _db.Products.FindAsync(new object[] { productId }, ct);
            if (product != null)
                product.UpdatedAt = DateTime.UtcNow;
        }

        private async Task<ProductEditViewModel> BuildEditViewAsync(ProductEditModel form, int? productId, OfferEditModel? newOffer, CancellationToken ct)
        {
            var offers = productId.HasValue
                ? await _db.Offers.AsNoTracking().Include(o => o.Store)
                    .Where(o => o.ProductId == productId).OrderBy(o => o.Price).ToListAsync(ct)
                : new List<Offer>();

            return new ProductEditViewModel
            {
                Form = form,
                Offers = offers,
                Stores = await _db.Stores.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct),
                KnownCategories = await _db.Products.AsNoTracking().Select(p => p.Category).Distinct().OrderBy(c => c).ToListAsync(ct),
                NewOffer = newOffer ?? new OfferEditModel { ProductId = productId ?? 0 },
            };
        }
    }

    public class AdminProductRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? Brand { get; init; }
        public string Category { get; init; } = string.Empty;
        public bool IsPublished { get; init; }
        public bool IsFeatured { get; init; }
        public int OfferCount { get; init; }
        public decimal? BestPrice { get; init; }
        public DateTime UpdatedAt { get; init; }
    }
}
