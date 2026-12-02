namespace Shoppky.Models
{
    public class ErrorViewModel
    {
        public int StatusCode { get; set; } = 500;
        public string? RequestId { get; set; }

        public string Title => StatusCode switch
        {
            404 => "Page not found",
            400 => "Bad request",
            403 => "Access denied",
            429 => "Too many requests",
            _ when StatusCode >= 500 => "Something went wrong",
            _ => "Request failed",
        };

        public string Message => StatusCode switch
        {
            404 => "The gadget or page you were looking for doesn't exist or has been removed.",
            400 => "The request could not be processed. Please reload the page and try again.",
            429 => "You're doing that too often. Please wait a few minutes and try again.",
            _ when StatusCode >= 500 => "An unexpected error occurred. Please try again shortly.",
            _ => "The request could not be completed.",
        };
    }
}
