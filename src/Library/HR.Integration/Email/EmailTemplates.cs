using System.Net;

namespace HR.Integration.Email
{
    // HTML e-mail layout used for every HRMS e-mail.
    // Built with tables and inline styles so it looks the same in Gmail, Outlook and phone mail apps.
    // The colour, icon and badge are chosen from the notification title:
    //   approved / hired / accepted  -> green "Approved"
    //   rejected / declined          -> red   "Not approved"
    //   new ... request              -> amber "Action needed"
    //   application / interview / offer -> blue "Application update"
    //   anything else                -> purple "Notification"
    public static class EmailTemplates
    {
        private record Theme(string Color, string Soft, string Icon, string Badge);

        private static Theme ThemeFor(string title)
        {
            var t = title.ToLowerInvariant();
            if (t.Contains("approved") || t.Contains("hired") || t.Contains("accepted") || t.Contains("working"))
                return new Theme("#16a34a", "#dcfce7", "&#10004;", "Approved");
            if (t.Contains("rejected") || t.Contains("declined") || t.Contains("cancelled"))
                return new Theme("#dc2626", "#fee2e2", "&#10006;", "Not approved");
            if (t.Contains("new ") && t.Contains("request"))
                return new Theme("#d97706", "#fef3c7", "&#9888;", "Action needed");
            if (t.Contains("application") || t.Contains("interview") || t.Contains("offer"))
                return new Theme("#2563eb", "#dbeafe", "&#128188;", "Application update");
            return new Theme("#7c3aed", "#ede9fe", "&#128276;", "Notification");
        }

        public static string Notification(string recipientName, string title, string? message, string? link)
        {
            static string e(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);
            var th = ThemeFor(title);
            var firstName = (recipientName ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "there";
            var date = DateTime.Now.ToString("dddd, dd MMMM yyyy · hh:mm tt");

            var button = string.IsNullOrWhiteSpace(link) ? "" : $@"
              <tr><td style=""padding:6px 32px 8px"">
                <table role=""presentation"" cellpadding=""0"" cellspacing=""0""><tr>
                  <td style=""background:{th.Color};border-radius:10px"">
                    <a href=""{e(link)}"" style=""display:inline-block;padding:13px 26px;font-family:Segoe UI,Arial,sans-serif;font-size:15px;font-weight:600;color:#ffffff;text-decoration:none"">Open in HRMS &rarr;</a>
                  </td></tr></table>
                <p style=""margin:12px 0 0;font-size:12px;color:#94a3b8"">Button not working? Copy this link: <a href=""{e(link)}"" style=""color:{th.Color}"">{e(link)}</a></p>
              </td></tr>";

            return $@"<!DOCTYPE html>
<html lang=""en""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1""><title>{e(title)}</title></head>
<body style=""margin:0;padding:0;background:#eef1f7"">
  <!-- preview text shown in the inbox list -->
  <div style=""display:none;max-height:0;overflow:hidden"">{e(message)}</div>
  <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""background:#eef1f7;padding:32px 12px;font-family:Segoe UI,Arial,sans-serif"">
    <tr><td align=""center"">
      <table role=""presentation"" width=""600"" cellpadding=""0"" cellspacing=""0"" style=""max-width:600px;width:100%"">

        <!-- brand bar -->
        <tr><td style=""padding:0 4px 14px"">
          <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0""><tr>
            <td style=""font-size:0"">
              <span style=""display:inline-block;width:34px;height:34px;line-height:34px;text-align:center;border-radius:9px;background:#6d28d9;color:#ffffff;font-size:14px;font-weight:800;vertical-align:middle"">HR</span>
              <span style=""display:inline-block;margin-left:10px;font-size:17px;font-weight:800;color:#1e1b4b;vertical-align:middle"">HRMS</span>
            </td>
            <td align=""right"" style=""font-size:12px;color:#64748b"">HR &amp; Recruitment</td>
          </tr></table>
        </td></tr>

        <!-- card -->
        <tr><td style=""background:#ffffff;border-radius:16px;overflow:hidden;box-shadow:0 4px 18px rgba(15,23,42,.08)"">
          <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"">
            <tr><td style=""height:6px;background:{th.Color};font-size:0;line-height:0"">&nbsp;</td></tr>

            <tr><td style=""padding:30px 32px 6px"">
              <table role=""presentation"" cellpadding=""0"" cellspacing=""0""><tr>
                <td style=""width:52px;height:52px;border-radius:14px;background:{th.Soft};color:{th.Color};font-size:24px;text-align:center;vertical-align:middle"">{th.Icon}</td>
                <td style=""padding-left:14px"">
                  <span style=""display:inline-block;padding:3px 10px;border-radius:99px;background:{th.Soft};color:{th.Color};font-size:11px;font-weight:700;letter-spacing:.4px;text-transform:uppercase"">{th.Badge}</span>
                  <div style=""font-size:12px;color:#94a3b8;margin-top:6px"">{e(date)}</div>
                </td>
              </tr></table>
            </td></tr>

            <tr><td style=""padding:18px 32px 0"">
              <p style=""margin:0 0 6px;font-size:15px;color:#334155"">Hello {e(firstName)},</p>
              <h1 style=""margin:0 0 14px;font-size:22px;line-height:1.3;color:#0f172a"">{e(title)}</h1>
            </td></tr>

            <tr><td style=""padding:0 32px 18px"">
              <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0""><tr>
                <td style=""background:#f8fafc;border-left:4px solid {th.Color};border-radius:8px;padding:16px 18px;font-size:15px;line-height:1.6;color:#334155"">{e(message)}</td>
              </tr></table>
            </td></tr>
            {button}
            <tr><td style=""padding:18px 32px 28px;font-size:14px;color:#475569;line-height:1.6"">
              Regards,<br><b style=""color:#0f172a"">HR Team</b>
            </td></tr>
          </table>
        </td></tr>

        <!-- footer -->
        <tr><td style=""padding:18px 16px 0;text-align:center;font-size:12px;line-height:1.6;color:#94a3b8"">
          This is an automatic message from <b>HRMS – HR &amp; Recruitment Management System</b>.<br>
          Please do not reply to this e-mail. You receive it because you have an account in HRMS.
        </td></tr>
      </table>
    </td></tr>
  </table>
</body></html>";
        }
    }
}
