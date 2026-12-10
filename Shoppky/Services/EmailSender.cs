using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace Shoppky.Services
{
    /// <summary>Bound from the "Email" configuration section.</summary>
    public class EmailOptions
    {
        public const string Section = "Email";

        /// <summary>Sender address, e.g. "Shoppky &lt;alerts@shoppky.example&gt;".</summary>
        public string From { get; set; } = "Shoppky <no-reply@localhost>";

        public string? SmtpHost { get; set; }
        public int SmtpPort { get; set; } = 587;
        public bool SmtpEnableSsl { get; set; } = true;

        /// <summary>Keep in appsettings.Local.json or an environment variable (Email__SmtpPassword); never commit it.</summary>
        public string? SmtpUsername { get; set; }
        public string? SmtpPassword { get; set; }

        public bool SmtpConfigured => !string.IsNullOrWhiteSpace(SmtpHost);
    }

    public interface IEmailSender
    {
        /// <summary>True when messages really leave the server (not just the log).</summary>
        bool DeliversMail { get; }

        Task SendAsync(string to, string subject, string textBody, CancellationToken ct);
    }

    /// <summary>Sends plain-text email through the configured SMTP server.</summary>
    public class SmtpEmailSender : IEmailSender
    {
        private readonly EmailOptions _options;

        public SmtpEmailSender(IOptions<EmailOptions> options)
        {
            _options = options.Value;
        }

        public bool DeliversMail => true;

        public async Task SendAsync(string to, string subject, string textBody, CancellationToken ct)
        {
            using var message = new MailMessage(new MailAddress(_options.From).ToString(), to)
            {
                Subject = OneLine(subject),
                Body = textBody,
                IsBodyHtml = false,
            };
            using var client = new SmtpClient(_options.SmtpHost, _options.SmtpPort)
            {
                EnableSsl = _options.SmtpEnableSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network,
            };
            if (!string.IsNullOrEmpty(_options.SmtpUsername))
                client.Credentials = new NetworkCredential(_options.SmtpUsername, _options.SmtpPassword);

            await client.SendMailAsync(message, ct);
        }

        private static string OneLine(string value) => value.Replace('\r', ' ').Replace('\n', ' ');
    }

    /// <summary>Development stand-in: writes each email to the log instead of sending it.</summary>
    public class LogEmailSender : IEmailSender
    {
        private readonly ILogger<LogEmailSender> _logger;

        public LogEmailSender(ILogger<LogEmailSender> logger)
        {
            _logger = logger;
        }

        public bool DeliversMail => false;

        public Task SendAsync(string to, string subject, string textBody, CancellationToken ct)
        {
            _logger.LogWarning("Email not sent (no SMTP server configured). To: {To}\nSubject: {Subject}\n{Body}", to, subject, textBody);
            return Task.CompletedTask;
        }
    }
}
