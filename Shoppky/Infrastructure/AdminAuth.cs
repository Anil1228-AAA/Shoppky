using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Shoppky.Data;
using Shoppky.Models;

namespace Shoppky.Infrastructure
{
    public static class AdminAuth
    {
        public const string LoginRateLimitPolicy = "admin-login";
        public const string SecurityStampClaim = "shoppky:stamp";

        public static ClaimsPrincipal CreatePrincipal(AdminUser user)
        {
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim(SecurityStampClaim, user.SecurityStamp),
            }, CookieAuthenticationDefaults.AuthenticationScheme);
            return new ClaimsPrincipal(identity);
        }

        public static int? GetUserId(ClaimsPrincipal principal) =>
            int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

        /// <summary>
        /// Signs the admin out when the account was deleted, deactivated or had its password
        /// changed since the cookie was issued.
        /// </summary>
        public static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
        {
            var id = context.Principal is null ? null : GetUserId(context.Principal);
            var stamp = context.Principal?.FindFirstValue(SecurityStampClaim);

            var valid = false;
            if (id.HasValue && stamp != null)
            {
                var db = context.HttpContext.RequestServices.GetRequiredService<ShoppkyDbContext>();
                valid = await db.AdminUsers.AsNoTracking()
                    .AnyAsync(u => u.Id == id && u.IsActive && u.SecurityStamp == stamp, context.HttpContext.RequestAborted);
            }

            if (!valid)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        }
    }
}
