using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using HR.Entities;
using HR.Framework;

namespace HR.Web.UI.Services
{
    // Public job board for job seekers outside the company.
    // Turns every OPEN job into one static web page (docs/jobs/index.html) inside the Git repository.
    // After a push, GitHub Pages serves it free for everyone: https://<user>.github.io/<repo>/jobs/
    // The page works without our server: it lists the jobs, has share buttons, Google "JobPosting" data,
    // and an Apply button (online form when the app is reachable, otherwise apply by e-mail).
    public class JobBoardPublisher
    {
        private readonly IConfiguration _config;
        private readonly IWebHostEnvironment _env;

        public JobBoardPublisher(IConfiguration config, IWebHostEnvironment env)
        {
            _config = config;
            _env = env;
        }

        public string PublicUrl => (_config["JobBoard:PublicUrl"] ?? "").TrimEnd('/') + "/";
        public string Company => _config["JobBoard:CompanyName"] is { Length: > 0 } c ? c : "HRMS";
        private string ApplyBaseUrl => (_config["JobBoard:ApplyBaseUrl"] ?? "").TrimEnd('/');
        private string ApplyEmail => _config["JobBoard:ApplyEmail"] is { Length: > 0 } e ? e : _config["SeedAdmin:Email"] ?? "";
        private string Location => _config["JobBoard:Location"] is { Length: > 0 } l ? l : "Dhaka, Bangladesh";

        // docs/jobs in the repository (found by walking up to the folder that contains .git).
        public string OutputFolder
        {
            get
            {
                var dir = new DirectoryInfo(_env.ContentRootPath);
                while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".git"))) dir = dir.Parent;
                return dir != null ? Path.Combine(dir.FullName, "docs", "jobs") : Path.Combine(_env.ContentRootPath, "App_Data", "jobboard");
            }
        }

        public DateTime? LastPublished => File.Exists(Path.Combine(OutputFolder, "index.html")) ? File.GetLastWriteTime(Path.Combine(OutputFolder, "index.html")) : null;

        public string JobLink(int jobId) => PublicUrl + "#job-" + jobId;

        public async Task<int> PublishAsync(IEnumerable<JobOpening> jobs)
        {
            var open = jobs.Where(j => j.Status == JobStatus.Open && j.Deadline.Date >= DateTime.Today).OrderBy(j => j.Deadline).ToList();
            Directory.CreateDirectory(OutputFolder);
            await File.WriteAllTextAsync(Path.Combine(OutputFolder, "index.html"), Build(open), Encoding.UTF8);
            return open.Count;
        }

        public string Build(List<JobOpening> open)
        {
            var inv = CultureInfo.InvariantCulture;
            string H(string? s) => WebUtility.HtmlEncode(s ?? "");
            string U(string s) => Uri.EscapeDataString(s);

            var cards = new StringBuilder();
            var ld = new List<object>();
            foreach (var j in open)
            {
                var link = JobLink(j.JobOpeningId);
                var dept = j.Department?.Name ?? "";
                var salary = j.SalaryMax > 0 ? $"৳ {j.SalaryMin.ToString("#,0", inv)} – {j.SalaryMax.ToString("#,0", inv)} / month" : "Negotiable";
                var reqs = string.Join("", (j.Requirements ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(r => r.Trim().TrimStart('-', '•', ' ')).Where(r => r.Length > 0).Select(r => $"<li>{H(r)}</li>"));
                var applyOnline = ApplyBaseUrl.Length > 0 ? $"<a class=\"btn primary\" href=\"{H(ApplyBaseUrl)}/Careers/Apply/{j.JobOpeningId}\" target=\"_blank\" rel=\"noopener\">Apply online</a>" : "";
                var mail = ApplyEmail.Length > 0
                    ? $"<a class=\"btn {(applyOnline.Length > 0 ? "" : "primary")}\" href=\"mailto:{H(ApplyEmail)}?subject={U($"Application: {j.Title} (Job #{j.JobOpeningId})")}&amp;body={U($"Dear HR,\n\nI would like to apply for the position of {j.Title}. Please find my CV attached.\n\nName:\nPhone:\n\nThank you.")}\">Apply by e-mail</a>"
                    : "";
                var shareText = $"{j.Title} – {Company} is hiring! Apply before {j.Deadline:dd MMM yyyy}: {link}";

                cards.Append($@"
<article class=""job"" id=""job-{j.JobOpeningId}"" data-search=""{H((j.Title + " " + dept + " " + j.EmploymentType + " " + j.Requirements).ToLowerInvariant())}"" data-dept=""{H(dept)}"">
  <div class=""top"">
    <div><h2>{H(j.Title)}</h2><div class=""meta"">{H(dept)} · {H(j.EmploymentType)} · {j.Vacancies} vacanc{(j.Vacancies == 1 ? "y" : "ies")} · {H(Location)}</div></div>
    <div class=""deadline"">Apply by<br><b>{j.Deadline.ToString("dd MMM yyyy", inv)}</b></div>
  </div>
  <div class=""salary"">{H(salary)}</div>
  <p>{H(j.Description).Replace("\n", "<br>")}</p>
  {(reqs.Length > 0 ? $"<h3>Requirements</h3><ul>{reqs}</ul>" : "")}
  <div class=""actions"">
    {applyOnline}{mail}
    <span class=""share"">Share:
      <a href=""https://www.linkedin.com/sharing/share-offsite/?url={U(link)}"" target=""_blank"" rel=""noopener"">LinkedIn</a>
      <a href=""https://www.facebook.com/sharer/sharer.php?u={U(link)}"" target=""_blank"" rel=""noopener"">Facebook</a>
      <a href=""https://wa.me/?text={U(shareText)}"" target=""_blank"" rel=""noopener"">WhatsApp</a>
      <a href=""#"" onclick=""navigator.clipboard.writeText('{H(link)}');this.textContent='Copied!';return false;"">Copy link</a>
    </span>
  </div>
</article>");

                // Google for Jobs structured data, so search engines can list the job.
                ld.Add(new Dictionary<string, object?>
                {
                    ["@context"] = "https://schema.org/",
                    ["@type"] = "JobPosting",
                    ["title"] = j.Title,
                    ["description"] = (j.Description + "\n\nRequirements:\n" + j.Requirements).Trim(),
                    ["datePosted"] = j.CreatedAt.ToString("yyyy-MM-dd", inv),
                    ["validThrough"] = j.Deadline.ToString("yyyy-MM-dd", inv),
                    ["employmentType"] = j.EmploymentType.Replace("-", "_").ToUpperInvariant(),
                    ["hiringOrganization"] = new { @type = "Organization", name = Company },
                    ["jobLocation"] = new { @type = "Place", address = new { @type = "PostalAddress", addressLocality = Location.Split(',')[0].Trim(), addressCountry = "BD" } },
                    ["baseSalary"] = j.SalaryMax > 0 ? new { @type = "MonetaryAmount", currency = "BDT", value = new { @type = "QuantitativeValue", minValue = j.SalaryMin, maxValue = j.SalaryMax, unitText = "MONTH" } } : null,
                    ["url"] = link
                });
            }

            var depts = open.Select(j => j.Department?.Name ?? "").Where(d => d.Length > 0).Distinct().OrderBy(d => d)
                .Select(d => $"<option>{H(d)}</option>");
            var json = JsonSerializer.Serialize(ld);   // escapes < and >, so it is safe inside <script>
            json = json.Replace("\"type\":", "\"@type\":");

            return $@"<!DOCTYPE html>
<html lang=""en"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1"">
<title>Careers at {H(Company)} – open jobs</title>
<meta name=""description"" content=""{open.Count} open position(s) at {H(Company)}. See the jobs and apply online."">
<meta property=""og:title"" content=""Careers at {H(Company)}"">
<meta property=""og:description"" content=""{open.Count} open position(s). Apply today."">
<script type=""application/ld+json"">{json}</script>
<style>
 *{{box-sizing:border-box}} body{{margin:0;font-family:'Segoe UI',Arial,sans-serif;background:#f7f8fc;color:#1f2937}}
 header{{background:#4f46e5;color:#fff;padding:36px 20px}} .wrap{{max-width:900px;margin:auto}}
 header h1{{margin:0 0 6px;font-size:30px}} header p{{margin:0;opacity:.9}}
 .tools{{display:flex;gap:10px;margin:-22px auto 18px;max-width:900px;padding:0 20px}}
 .tools input,.tools select{{flex:1;padding:12px 14px;border:1px solid #d1d5db;border-radius:10px;font-size:15px;background:#fff}} .tools select{{flex:0 0 220px}}
 main{{max-width:900px;margin:auto;padding:0 20px 40px}}
 .job{{background:#fff;border:1px solid #e5e7eb;border-radius:12px;padding:20px 22px;margin-bottom:14px}}
 .job:target{{border-color:#4f46e5;box-shadow:0 0 0 3px #e0e7ff}}
 .top{{display:flex;justify-content:space-between;gap:12px}} h2{{margin:0;font-size:20px}} h3{{font-size:14px;margin:14px 0 4px}}
 .meta{{color:#6b7280;font-size:14px;margin-top:3px}} .deadline{{text-align:right;font-size:12px;color:#6b7280;white-space:nowrap}} .deadline b{{color:#b45309;font-size:14px}}
 .salary{{display:inline-block;margin-top:10px;background:#ecfdf5;color:#047857;border-radius:8px;padding:3px 10px;font-weight:600;font-size:14px}}
 p,li{{line-height:1.55;font-size:15px}} ul{{margin:0;padding-left:20px}}
 .actions{{display:flex;flex-wrap:wrap;gap:8px;align-items:center;margin-top:14px;border-top:1px solid #f1f1f4;padding-top:14px}}
 .btn{{display:inline-block;padding:9px 16px;border-radius:8px;border:1px solid #4f46e5;color:#4f46e5;text-decoration:none;font-weight:600;font-size:14px}} .btn.primary{{background:#4f46e5;color:#fff}}
 .share{{margin-left:auto;font-size:13px;color:#6b7280}} .share a{{color:#4f46e5;margin-left:8px;text-decoration:none;font-weight:600}}
 .empty{{text-align:center;color:#6b7280;padding:40px}} footer{{text-align:center;color:#6b7280;font-size:13px;padding:20px}}
 @media(max-width:600px){{.tools{{flex-direction:column}} .tools select{{flex:1}} .share{{margin-left:0}}}}
</style>
</head>
<body>
<header><div class=""wrap""><h1>Careers at {H(Company)}</h1><p>{open.Count} open position(s) · updated {DateTime.Now.ToString("dd MMM yyyy, HH:mm", inv)}</p></div></header>
<div class=""tools""><input id=""q"" placeholder=""Search jobs, skills, departments…""><select id=""d""><option value="""">All departments</option>{string.Join("", depts)}</select></div>
<main>
{(open.Count == 0 ? "<div class=\"empty\">No open positions right now. Please check again soon.</div>" : cards.ToString())}
<div class=""empty"" id=""none"" style=""display:none"">No job matches your search.</div>
</main>
<footer>Published from the {H(Company)} HR &amp; Recruitment Management System.</footer>
<script>
 const q=document.getElementById('q'),d=document.getElementById('d');
 function f(){{let n=0;document.querySelectorAll('.job').forEach(j=>{{const ok=j.dataset.search.includes(q.value.toLowerCase())&&(!d.value||j.dataset.dept===d.value);j.style.display=ok?'':'none';if(ok)n++;}});document.getElementById('none').style.display=n?'none':'';}}
 q.oninput=f;d.onchange=f;
</script>
</body>
</html>";
        }
    }
}
