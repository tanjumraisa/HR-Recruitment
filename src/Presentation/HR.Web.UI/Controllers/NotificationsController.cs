using HR.Facade.Interface;
using HR.Integration.Email;
using HR.Web.UI.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HR.Web.UI.Controllers
{
    // Notifications of the logged-in user (bell icon in the top bar).
    [Authorize]
    public class NotificationsController : AppController
    {
        private readonly INotificationFacade _notifications;

        public NotificationsController(INotificationFacade notifications)
        {
            _notifications = notifications;
        }

        public async Task<IActionResult> Index() => View(await _notifications.GetMineAsync(User.GetUserId(), 100));

        public async Task<IActionResult> Open(int id)
        {
            var n = await _notifications.OpenAsync(id, User.GetUserId());
            if (n == null) return NotFound();
            return !string.IsNullOrEmpty(n.Link) && Url.IsLocalUrl(n.Link) ? Redirect(n.Link) : RedirectToAction(nameof(Index));
        }

        // Admin only: sends a test e-mail to check the SMTP settings.
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = HR.Framework.RoleNames.AdminOnly)]
        public async Task<IActionResult> SendTestEmail(string to, [FromServices] IEmailSender email)
        {
            if (!email.IsEnabled)
            {
                TempData["Error"] = "E-mail is switched off. Fill in the \"Smtp\" section in appsettings.json and set Enabled to true.";
                return RedirectToAction(nameof(Index));
            }
            if (string.IsNullOrWhiteSpace(to) || !to.Contains('@'))
            {
                TempData["Error"] = "Please enter a valid e-mail address.";
                return RedirectToAction(nameof(Index));
            }
            try
            {
                await email.SendAsync(to.Trim(), to.Trim(), "HRMS: test e-mail",
                    EmailTemplates.Notification(to.Trim(), "SMTP is working", "This is a test e-mail from the HRMS notification system.", null));
                TempData["Success"] = "Test e-mail sent to " + to.Trim() + ".";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Test e-mail failed: " + ex.Message;
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllRead()
        {
            await _notifications.MarkAllReadAsync(User.GetUserId());
            TempData["Success"] = "All notifications marked as read.";
            return RedirectToAction(nameof(Index));
        }
    }

    // Read-only list of the automatic audit trail.
    [Authorize(Roles = HR.Framework.RoleNames.AdminOnly)]
    public class AuditLogsController : AppController
    {
        private readonly IAuditLogFacade _audit;

        public AuditLogsController(IAuditLogFacade audit)
        {
            _audit = audit;
        }

        public async Task<IActionResult> Index(string? q, int page = 1)
        {
            const int pageSize = 30;
            var (items, total) = await _audit.SearchAsync(q, page, pageSize);
            ViewBag.Q = q;
            ViewBag.Page = Math.Max(1, page);
            ViewBag.TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
            ViewBag.Total = total;
            return View(items);
        }
    }
}
