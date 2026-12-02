using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shoppky.Data;
using Shoppky.Models;
using Shoppky.ViewModels;

namespace Shoppky.Controllers.Admin
{
    /// <summary>Retailers that gadgets can be bought from.</summary>
    public class AdminStoresController : AdminControllerBase
    {
        private readonly ShoppkyDbContext _db;
        private readonly ILogger<AdminStoresController> _logger;

        public AdminStoresController(ShoppkyDbContext db, ILogger<AdminStoresController> logger)
        {
            _db = db;
            _logger = logger;
        }

        [HttpGet("admin/stores")]
        public async Task<IActionResult> Index(CancellationToken ct) =>
            View(await BuildViewAsync(null, ct));

        [HttpPost("admin/stores")]
        public async Task<IActionResult> Create([Bind(Prefix = "NewStore")] StoreEditModel model, CancellationToken ct)
        {
            model.Name = model.Name?.Trim() ?? string.Empty;
            if (ModelState.IsValid && await _db.Stores.AnyAsync(s => s.Name == model.Name, ct))
                ModelState.AddModelError("NewStore.Name", "A store with that name already exists.");

            if (!ModelState.IsValid)
                return View(nameof(Index), await BuildViewAsync(model, ct));

            _db.Stores.Add(new Store
            {
                Name = model.Name,
                WebsiteUrl = string.IsNullOrWhiteSpace(model.WebsiteUrl) ? null : model.WebsiteUrl.Trim(),
                IsActive = model.IsActive,
            });
            await _db.SaveChangesAsync(ct);

            Success($"Store '{model.Name}' added.");
            return RedirectToAction(nameof(Index));
        }

        [HttpPost("admin/stores/{id:int}")]
        public async Task<IActionResult> Update(int id, StoreEditModel model, CancellationToken ct)
        {
            var store = await _db.Stores.FindAsync(new object[] { id }, ct);
            if (store == null)
                return NotFound();

            model.Name = model.Name?.Trim() ?? string.Empty;
            if (ModelState.IsValid && await _db.Stores.AnyAsync(s => s.Name == model.Name && s.Id != id, ct))
                ModelState.AddModelError(nameof(model.Name), "A store with that name already exists.");

            if (!ModelState.IsValid)
            {
                Error("Store not saved: " + string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)));
                return RedirectToAction(nameof(Index));
            }

            store.Name = model.Name;
            store.WebsiteUrl = string.IsNullOrWhiteSpace(model.WebsiteUrl) ? null : model.WebsiteUrl.Trim();
            store.IsActive = model.IsActive;
            await _db.SaveChangesAsync(ct);

            Success($"Store '{store.Name}' saved.");
            return RedirectToAction(nameof(Index));
        }

        [HttpPost("admin/stores/{id:int}/delete")]
        public async Task<IActionResult> Delete(int id, CancellationToken ct)
        {
            var store = await _db.Stores.FindAsync(new object[] { id }, ct);
            if (store == null)
                return NotFound();

            if (await _db.Offers.AnyAsync(o => o.StoreId == id, ct))
            {
                Error($"'{store.Name}' still has offers. Deactivate it instead, or remove its offers first.");
                return RedirectToAction(nameof(Index));
            }

            _db.Stores.Remove(store);
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Admin {Actor} deleted store {Store}", User.Identity?.Name, store.Name);

            Success($"Store '{store.Name}' deleted.");
            return RedirectToAction(nameof(Index));
        }

        private async Task<StoresViewModel> BuildViewAsync(StoreEditModel? newStore, CancellationToken ct)
        {
            var stores = await _db.Stores.AsNoTracking()
                .OrderBy(s => s.Name)
                .Select(s => new StoreListItem { Store = s, OfferCount = s.Offers.Count })
                .ToListAsync(ct);
            return new StoresViewModel { Stores = stores, NewStore = newStore ?? new StoreEditModel() };
        }
    }
}
