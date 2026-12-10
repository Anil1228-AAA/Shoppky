namespace Shoppky.Infrastructure
{
    /// <summary>
    /// Adds browser security headers to every response. The Content-Security-Policy allows
    /// scripts and styles only from this site, so views must not use inline script or style.
    /// Product images may come from any https host.
    /// </summary>
    public class SecurityHeadersMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly string _csp;

        public SecurityHeadersMiddleware(RequestDelegate next, IHostEnvironment env)
        {
            _next = next;
            // Development: allow the hot-reload websocket.
            var connect = env.IsDevelopment() ? "'self' ws: wss:" : "'self'";
            _csp = string.Join("; ",
                "default-src 'self'",
                "img-src 'self' https: data: blob:", // blob: previews an image chosen for upload
                "script-src 'self'",
                "style-src 'self'",
                "font-src 'self'",
                $"connect-src {connect}",
                "object-src 'none'",
                "base-uri 'self'",
                "form-action 'self'",
                "frame-ancestors 'none'");
        }

        public Task InvokeAsync(HttpContext context)
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers["Content-Security-Policy"] = _csp;
                headers["X-Content-Type-Options"] = "nosniff";
                headers["X-Frame-Options"] = "DENY";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                return Task.CompletedTask;
            });
            return _next(context);
        }
    }
}
