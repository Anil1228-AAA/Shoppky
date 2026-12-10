using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace Shoppky.Services
{
    /// <summary>Bound from the "Uploads" configuration section.</summary>
    public class UploadOptions
    {
        public const string Section = "Uploads";

        /// <summary>
        /// Folder for uploaded product images, absolute or relative to the app's content root.
        /// Keep it outside wwwroot and on persistent storage. With more than one server, point every
        /// server at the same shared folder (or move images to blob storage).
        /// </summary>
        public string Path { get; set; } = "App_Data/uploads";

        public long MaxImageBytes { get; set; } = 5 * 1024 * 1024;
    }

    /// <summary>
    /// Saves product images uploaded in the admin panel and serves them from /uploads.
    /// Only JPEG, PNG and WebP are accepted, checked by their content rather than the file name,
    /// and every file gets a random name, so an upload can never be served as HTML or script.
    /// </summary>
    public partial class ImageStore
    {
        public const string RequestPath = "/uploads";

        private readonly ILogger<ImageStore> _logger;

        public ImageStore(IOptions<UploadOptions> options, IHostEnvironment env, ILogger<ImageStore> logger)
        {
            _logger = logger;
            MaxBytes = options.Value.MaxImageBytes;
            Folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(env.ContentRootPath, options.Value.Path));
            Directory.CreateDirectory(Folder);
        }

        public string Folder { get; }
        public long MaxBytes { get; }

        /// <summary>True for a path this store produced, e.g. /uploads/3f2a….jpg.</summary>
        public static bool IsUploadPath(string? value) => value != null && UploadPathPattern().IsMatch(value);

        /// <summary>Saves the image and returns its site path, or an error message for the visitor.</summary>
        public async Task<(string? Path, string? Error)> SaveAsync(IFormFile file, CancellationToken ct)
        {
            if (file.Length == 0)
                return (null, "The image file is empty.");
            if (file.Length > MaxBytes)
                return (null, $"The image is larger than {MaxBytes / (1024 * 1024)} MB.");

            await using var input = file.OpenReadStream();
            var header = new byte[12];
            var read = await input.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
            var extension = DetectExtension(header.AsSpan(0, read));
            if (extension == null)
                return (null, "Upload a JPEG, PNG or WebP image.");

            var name = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant() + extension;
            var target = System.IO.Path.Combine(Folder, name);

            input.Position = 0;
            await using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await input.CopyToAsync(output, ct);
            }

            return ($"{RequestPath}/{name}", null);
        }

        /// <summary>Deletes an uploaded image. Ignores anything that isn't one of ours.</summary>
        public void Delete(string? path)
        {
            if (!IsUploadPath(path))
                return;
            try
            {
                File.Delete(System.IO.Path.Combine(Folder, path![(RequestPath.Length + 1)..]));
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "Could not delete uploaded image {Path}", path);
            }
        }

        private static string? DetectExtension(ReadOnlySpan<byte> h)
        {
            if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF)
                return ".jpg";
            if (h.Length >= 8 && h[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
                return ".png";
            if (h.Length >= 12 && h[..4].SequenceEqual("RIFF"u8) && h[8..12].SequenceEqual("WEBP"u8))
                return ".webp";
            return null;
        }

        [GeneratedRegex(@"^/uploads/[0-9a-f]{32}\.(jpg|png|webp)$")]
        private static partial Regex UploadPathPattern();
    }

    /// <summary>An image location: a full http(s) URL, or an image uploaded to this site.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class ImageLocationAttribute : System.ComponentModel.DataAnnotations.ValidationAttribute
    {
        public ImageLocationAttribute() : base("{0} must be a full http:// or https:// URL, or an uploaded image.") { }

        public override bool IsValid(object? value) =>
            value is null or "" || (value is string s && (HttpUrlAttribute.IsHttpUrl(s) || ImageStore.IsUploadPath(s)));
    }
}
