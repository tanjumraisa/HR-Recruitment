using System.Net;
using System.Net.Mail;

namespace HR.Integration.Email
{
    // Sends e-mail through any SMTP server (Gmail, Outlook, company mail server ...)
    // using the built-in System.Net.Mail classes, so no extra NuGet package is needed.
    public class SmtpEmailSender : IEmailSender
    {
        private readonly SmtpSettings _settings;

        public SmtpEmailSender(SmtpSettings settings)
        {
            _settings = settings;
        }

        public bool IsEnabled => _settings.IsConfigured;

        public async Task SendAsync(string toEmail, string toName, string subject, string htmlBody, CancellationToken cancellationToken = default)
        {
            if (!IsEnabled) return;

            using var message = new MailMessage
            {
                From = new MailAddress(_settings.FromEmail, _settings.FromName),
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true
            };
            message.To.Add(new MailAddress(toEmail, toName));

            using var client = new SmtpClient(_settings.Host, _settings.Port)
            {
                EnableSsl = _settings.EnableSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 20000
            };
            if (!string.IsNullOrWhiteSpace(_settings.UserName))
                client.Credentials = new NetworkCredential(_settings.UserName, _settings.Password);

            await client.SendMailAsync(message, cancellationToken);
        }
    }
}
