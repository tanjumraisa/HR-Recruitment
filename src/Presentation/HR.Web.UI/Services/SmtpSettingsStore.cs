using System.Text.Json;
using HR.Integration.Email;
using Microsoft.AspNetCore.DataProtection;

namespace HR.Web.UI.Services
{
    // Saves the SMTP settings entered on the "Email settings" page to App_Data/smtp-settings.json.
    // The password is encrypted with ASP.NET Core Data Protection, so the file never holds it as plain text.
    // At start-up the saved values are copied into the SmtpSettings object that the e-mail sender uses.
    public class SmtpSettingsStore
    {
        private readonly string _path;
        private readonly IDataProtector _protector;
        private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

        public SmtpSettingsStore(IWebHostEnvironment env, IDataProtectionProvider protection)
        {
            _path = Path.Combine(env.ContentRootPath, "App_Data", "smtp-settings.json");
            _protector = protection.CreateProtector("HR.Smtp.Password");
        }

        private class Saved
        {
            public bool Enabled { get; set; }
            public string Host { get; set; } = string.Empty;
            public int Port { get; set; }
            public bool EnableSsl { get; set; }
            public string UserName { get; set; } = string.Empty;
            public string ProtectedPassword { get; set; } = string.Empty;
            public string FromEmail { get; set; } = string.Empty;
            public string FromName { get; set; } = string.Empty;
            public string AppBaseUrl { get; set; } = string.Empty;
        }

        public bool HasSavedFile => File.Exists(_path);

        // Copies the saved values into the live settings object (no file = keep appsettings.json values).
        public void LoadInto(SmtpSettings target)
        {
            if (!File.Exists(_path)) return;
            var s = JsonSerializer.Deserialize<Saved>(File.ReadAllText(_path));
            if (s == null) return;
            target.Enabled = s.Enabled;
            target.Host = s.Host;
            target.Port = s.Port;
            target.EnableSsl = s.EnableSsl;
            target.UserName = s.UserName;
            target.FromEmail = s.FromEmail;
            target.FromName = s.FromName;
            target.AppBaseUrl = s.AppBaseUrl;
            try
            {
                target.Password = string.IsNullOrEmpty(s.ProtectedPassword) ? string.Empty : _protector.Unprotect(s.ProtectedPassword);
            }
            catch
            {
                target.Password = string.Empty;   // encryption keys changed (other PC / user) – enter the password again
            }
        }

        public void Save(SmtpSettings source)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var s = new Saved
            {
                Enabled = source.Enabled,
                Host = source.Host,
                Port = source.Port,
                EnableSsl = source.EnableSsl,
                UserName = source.UserName,
                ProtectedPassword = string.IsNullOrEmpty(source.Password) ? string.Empty : _protector.Protect(source.Password),
                FromEmail = source.FromEmail,
                FromName = source.FromName,
                AppBaseUrl = source.AppBaseUrl
            };
            File.WriteAllText(_path, JsonSerializer.Serialize(s, Json));
        }
    }
}
