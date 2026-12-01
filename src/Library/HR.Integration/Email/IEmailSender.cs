namespace HR.Integration.Email
{
    public interface IEmailSender
    {
        bool IsEnabled { get; }

        // Sends one HTML e-mail. Throws when the SMTP server refuses it.
        Task SendAsync(string toEmail, string toName, string subject, string htmlBody, CancellationToken cancellationToken = default);
    }
}
