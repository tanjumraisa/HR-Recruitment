using HR.DataAccess;
using HR.Integration.Email;
using Microsoft.EntityFrameworkCore;

namespace HR.Web.UI.Services
{
    // Background service: takes notification ids from the queue, loads the notification and the
    // user's e-mail address, and sends it with SMTP. Failures are only logged (the app keeps working).
    public class NotificationEmailWorker : BackgroundService
    {
        private readonly NotificationEmailQueue _queue;
        private readonly IServiceScopeFactory _scopes;
        private readonly IEmailSender _email;
        private readonly SmtpSettings _settings;
        private readonly ILogger<NotificationEmailWorker> _log;

        public NotificationEmailWorker(NotificationEmailQueue queue, IServiceScopeFactory scopes, IEmailSender email,
            SmtpSettings settings, ILogger<NotificationEmailWorker> log)
        {
            _queue = queue;
            _scopes = scopes;
            _email = email;
            _settings = settings;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (var id in _queue.ReadAllAsync(stoppingToken))
            {
                if (!_email.IsEnabled) continue;   // SMTP switched off in appsettings.json
                try
                {
                    await SendAsync(id, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _log.LogWarning(ex, "E-mail for notification {NotificationId} could not be sent.", id);
                }
            }
        }

        private async Task SendAsync(int notificationId, CancellationToken ct)
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var item = await db.Notifications.AsNoTracking()
                .Where(n => n.NotificationId == notificationId)
                .Select(n => new { n.Title, n.Message, n.Link, n.User.Email, n.User.FullName, n.User.IsActive })
                .FirstOrDefaultAsync(ct);

            if (item == null || !item.IsActive || !IsRealAddress(item.Email)) return;

            var link = item.Link;
            if (!string.IsNullOrEmpty(link) && link.StartsWith('/') && !string.IsNullOrWhiteSpace(_settings.AppBaseUrl))
                link = _settings.AppBaseUrl.TrimEnd('/') + link;
            else if (!string.IsNullOrEmpty(link) && link.StartsWith('/'))
                link = null;   // no base URL configured, a relative link would not work in an e-mail

            var html = EmailTemplates.Notification(item.FullName, item.Title, item.Message, link);
            await _email.SendAsync(item.Email, item.FullName, "HRMS: " + item.Title, html, ct);
            _log.LogInformation("Notification {NotificationId} e-mailed to {Email}.", notificationId, item.Email);
        }

        // Demo accounts such as admin@hr.local cannot receive mail.
        private static bool IsRealAddress(string? email) =>
            !string.IsNullOrWhiteSpace(email) && email.Contains('@') && !email.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
    }
}
