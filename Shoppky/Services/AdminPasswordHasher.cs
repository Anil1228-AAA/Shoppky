using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Shoppky.Models;

namespace Shoppky.Services
{
    /// <summary>
    /// Hashes admin passwords with ASP.NET Core Identity's salted PBKDF2 hasher.
    /// Hashes made by the earlier version of the site (unsalted SHA-256, Base64) still verify,
    /// and are reported as needing a rehash so they are upgraded at the next successful login.
    /// </summary>
    public class AdminPasswordHasher
    {
        public const int MinPasswordLength = 10;

        private readonly PasswordHasher<AdminUser> _hasher = new();

        public string Hash(AdminUser user, string password) => _hasher.HashPassword(user, password);

        public PasswordVerificationResult Verify(AdminUser user, string password)
        {
            if (string.IsNullOrEmpty(user.PasswordHash) || string.IsNullOrEmpty(password))
                return PasswordVerificationResult.Failed;

            if (IsLegacySha256(user.PasswordHash))
            {
                var legacy = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
                return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(legacy), Encoding.ASCII.GetBytes(user.PasswordHash))
                    ? PasswordVerificationResult.SuccessRehashNeeded
                    : PasswordVerificationResult.Failed;
            }

            try
            {
                return _hasher.VerifyHashedPassword(user, user.PasswordHash, password);
            }
            catch (FormatException)
            {
                return PasswordVerificationResult.Failed;
            }
        }

        /// <summary>A Base64 SHA-256 digest is exactly 44 chars; Identity hashes are much longer.</summary>
        private static bool IsLegacySha256(string hash) => hash.Length == 44 && hash.EndsWith('=');

        /// <summary>Returns an error message, or null when the password is acceptable.</summary>
        public static string? Validate(string? password)
        {
            if (string.IsNullOrWhiteSpace(password))
                return "Password is required.";
            if (password.Length < MinPasswordLength)
                return $"Password must be at least {MinPasswordLength} characters.";
            if (password.Length > 256)
                return "Password must be at most 256 characters.";
            return null;
        }
    }
}
