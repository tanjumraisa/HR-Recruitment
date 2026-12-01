namespace HR.Integration.Email
{
    // "Smtp" section of appsettings.json.
    public class SmtpSettings
    {
        public bool Enabled { get; set; }
        public string Host { get; set; } = "smtp.gmail.com";
        public int Port { get; set; } = 587;
        public bool EnableSsl { get; set; } = true;
        public string UserName { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string FromEmail { get; set; } = string.Empty;
        public string FromName { get; set; } = "HRMS";

        // Used to turn relative notification links (/Leaves/5) into full links in the e-mail.
        public string AppBaseUrl { get; set; } = string.Empty;

        public bool IsConfigured =>
            Enabled && !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(FromEmail);
    }
}
