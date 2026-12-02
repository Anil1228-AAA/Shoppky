using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Shoppky.Infrastructure;

namespace Shoppky.Controllers.Admin
{
    /// <summary>Every admin page requires sign-in, is never cached, and is hidden from search engines.</summary>
    [Authorize]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public abstract class AdminControllerBase : Controller
    {
        protected int CurrentUserId => AdminAuth.GetUserId(User) ?? 0;

        protected void Success(string message) => TempData["Success"] = message;
        protected void Error(string message) => TempData["Error"] = message;

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            base.OnActionExecuting(context);
        }
    }
}
