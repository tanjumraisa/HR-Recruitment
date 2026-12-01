using System.ComponentModel.DataAnnotations;
using HR.Framework;
using HR.Integration.Email;
using HR.Web.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HR.Web.UI.Controllers
{
    public class EmailSettingsViewModel
    {
        public bool Enabled { get; set; }

        [Required, StringLength(100), Display(Name = "SMTP server")]
        public string Host { get; set; } = "smtp.gmail.com";

        [Range(1, 65535)]
        public int Port { get; set; } = 587;

        [Display(Name = "Use SSL / TLS")]
        public bool EnableSsl { get; set; } = true;

        [StringLength(150), Display(Name = "Login e-mail (user name)")]
        public string? UserName { get; set; }

        [StringLength(200), Display(Name = "App password")]
        public string? Password { get; set; }

        [Required, EmailAddress, StringLength(150), Display(Name = "From e-mail")]
        public string FromEmail { get; set; } = string.Empty;

        [Required, StringLength(100), Display(Name = "From name")]
        public string FromName { get; set; } = "HRMS";

        [StringLength(200), Display(Name = "Website address")]
        public string? AppBaseUrl { get; set; }

        public bool HasPassword { get; set; }
        public string? TestTo { get; set; }
    }

    // Admin screen to enter the SMTP (e-mail) settings from the browser instead of editing files.
    // Changes take effect immediately – no restart needed.
    [Authorize(Roles = RoleNames.AdminOnly)]
    public class EmailSettingsController : AppController
    {
        private readonly SmtpSettings _settings;
        private readonly SmtpSettingsStore _store;
        private readonly IEmailSender _email;

        public EmailSettingsController(SmtpSettings settings, SmtpSettingsStore store, IEmailSender email)
        {
            _settings = settings;
            _store = store;
            _email = email;
        }

        [HttpGet]
        public IActionResult Index() => View(new EmailSettingsViewModel
        {
            Enabled = _settings.Enabled,
            Host = _settings.Host,
            Port = _settings.Port,
            EnableSsl = _settings.EnableSsl,
            UserName = _settings.UserName,
            FromEmail = _settings.FromEmail,
            FromName = _settings.FromName,
            AppBaseUrl = string.IsNullOrWhiteSpace(_settings.AppBaseUrl) ? $"{Request.Scheme}://{Request.Host}" : _settings.AppBaseUrl,
            HasPassword = !string.IsNullOrEmpty(_settings.Password),
            TestTo = _settings.FromEmail
        });

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult Index(EmailSettingsViewModel model)
        {
            if (model.Enabled && string.IsNullOrWhiteSpace(model.Password) && string.IsNullOrEmpty(_settings.Password) && !string.IsNullOrWhiteSpace(model.UserName))
                ModelState.AddModelError(nameof(model.Password), "Please enter the app password.");

            if (!ModelState.IsValid)
            {
                model.HasPassword = !string.IsNullOrEmpty(_settings.Password);
                return View(model);
            }

            _settings.Enabled = model.Enabled;
            _settings.Host = model.Host.Trim();
            _settings.Port = model.Port;
            _settings.EnableSsl = model.EnableSsl;
            _settings.UserName = model.UserName?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(model.Password))
                _settings.Password = model.Password.Replace(" ", "");   // Gmail shows app passwords in groups of 4
            _settings.FromEmail = model.FromEmail.Trim();
            _settings.FromName = model.FromName.Trim();
            _settings.AppBaseUrl = model.AppBaseUrl?.Trim().TrimEnd('/') ?? string.Empty;
            _store.Save(_settings);

            TempData["Success"] = model.Enabled ? "E-mail settings saved. E-mail sending is ON." : "E-mail settings saved. E-mail sending is OFF.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Test(string? testTo)
        {
            if (!_email.IsEnabled)
            {
                TempData["Error"] = "Turn on e-mail sending and save the settings first.";
                return RedirectToAction(nameof(Index));
            }
            if (string.IsNullOrWhiteSpace(testTo) || !testTo.Contains('@'))
            {
                TempData["Error"] = "Please enter a valid e-mail address for the test.";
                return RedirectToAction(nameof(Index));
            }
            try
            {
                await _email.SendAsync(testTo.Trim(), testTo.Trim(), "HRMS: test e-mail",
                    EmailTemplates.Notification(testTo.Trim(), "SMTP is working", "Your HRMS e-mail settings are correct. Notifications will now be e-mailed to users.", null));
                TempData["Success"] = "Test e-mail sent to " + testTo.Trim() + ". Check the inbox (and the Spam folder).";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Test e-mail failed: " + (ex.InnerException?.Message ?? ex.Message);
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
