namespace Shoppky.Services
{
    /// <summary>
    /// The visitor's "compare" selection: up to <see cref="MaxItems"/> gadget ids kept in a
    /// plain cookie, so no server-side session is needed.
    /// </summary>
    public static class CompareList
    {
        public const string CookieName = "shoppky_compare";
        public const int MaxItems = 4;

        public static List<int> Parse(string? cookieValue)
        {
            var ids = new List<int>();
            if (string.IsNullOrEmpty(cookieValue))
                return ids;

            foreach (var part in cookieValue.Split('-', StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(part, out var id) && id > 0 && !ids.Contains(id))
                    ids.Add(id);
                if (ids.Count == MaxItems)
                    break;
            }
            return ids;
        }

        public static string Serialize(IEnumerable<int> ids) => string.Join('-', ids);

        public static List<int> Read(HttpRequest request) => Parse(request.Cookies[CookieName]);

        public static void Write(HttpResponse response, IReadOnlyCollection<int> ids)
        {
            if (ids.Count == 0)
            {
                response.Cookies.Delete(CookieName);
                return;
            }

            response.Cookies.Append(CookieName, Serialize(ids), new CookieOptions
            {
                HttpOnly = true,
                Secure = response.HttpContext.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                IsEssential = true, // functional cookie that the visitor asked for
                MaxAge = TimeSpan.FromDays(30),
            });
        }
    }
}
