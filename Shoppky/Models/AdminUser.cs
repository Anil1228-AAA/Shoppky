namespace Shoppky.Models
{
    public class AdminUser
    {
        public int Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public string? FullName { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? LastLogin { get; set; }

        /// <summary>
        /// Changes whenever the password changes or the account is deactivated,
        /// which signs out every existing session for this user.
        /// </summary>
        public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");
    }
}
