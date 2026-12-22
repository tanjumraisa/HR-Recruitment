using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using HR.Web.UI.Helpers;

namespace HR.Web.UI.Services
{
    // Demo data for the AI recruitment assistant.
    // For every OPEN job it creates three applicants whose CV is written from that job's own requirements:
    //   1. a perfect match   (all requirements, more experience than asked)
    //   2. a good match      (same field, about half of the requirements, less experience)
    //   3. a weak match      (a different field)
    // so "AI screening / Rank candidates" shows a clear ranking for every job.
    // CVs are real .docx files (a zip of XML, built here without any library) saved in App_Data/resumes,
    // exactly like an uploaded CV, and the normal business rules are used to apply (job open, deadline, no duplicates).
    public class DemoApplicantGenerator
    {
        private readonly IWebHostEnvironment _env;
        private readonly ICandidateFacade _candidates;
        private readonly IJobApplicationFacade _applications;

        public DemoApplicantGenerator(IWebHostEnvironment env, ICandidateFacade candidates, IJobApplicationFacade applications)
        {
            _env = env;
            _candidates = candidates;
            _applications = applications;
        }

        private enum Fit { Perfect, Good, Weak }

        private static readonly string[] FirstNames = { "Nafisa", "Tanvir", "Sumaiya", "Rakibul", "Farzana", "Mahmud", "Ishrat", "Ashikur", "Nusaiba", "Shahriar", "Tasnim", "Imran", "Jannatul", "Arafat", "Maliha", "Sakib", "Rifat", "Anika", "Zahid", "Mehnaz" };
        private static readonly string[] LastNames = { "Rahman", "Hossain", "Islam", "Chowdhury", "Ahmed", "Karim", "Haque", "Siddique", "Uddin", "Khan", "Alam", "Sarker", "Mahmud", "Kabir" };

        public async Task<(int Added, int Skipped, List<string> Notes)> AddForOpenJobsAsync(IEnumerable<JobOpening> jobs)
        {
            var open = jobs.Where(j => j.Status == JobStatus.Open && j.Deadline.Date >= DateTime.Today).OrderBy(j => j.JobOpeningId).ToList();
            if (open.Count == 0) throw new BusinessException("There is no open job with a future deadline. Publish a job first.");

            var all = await _candidates.GetCandidatesAsync();
            var existing = all.Select(c => c.Email.ToLowerInvariant()).ToHashSet();
            var nameOf = all.ToDictionary(c => c.CandidateId, c => c.FullName);
            // job id -> names that already applied (so clicking the button twice adds nothing new)
            var applied = (await _applications.GetJobApplicationsAsync())
                .GroupBy(a => a.JobOpeningId)
                .ToDictionary(g => g.Key, g => g.Select(a => nameOf.TryGetValue(a.CandidateId, out var n) ? n : "").ToHashSet());
            int added = 0, skipped = 0;
            var notes = new List<string>();

            foreach (var job in open)
            {
                foreach (var fit in new[] { Fit.Perfect, Fit.Good, Fit.Weak })
                {
                    var seed = job.JobOpeningId * 3 + (int)fit;
                    var first = FirstNames[seed % FirstNames.Length];
                    var last = LastNames[(seed * 5 + job.JobOpeningId * 3) % LastNames.Length];
                    if (applied.TryGetValue(job.JobOpeningId, out var names) && names.Contains($"{first} {last}")) { skipped++; continue; }
                    // short, easy e-mail: first name only, e.g. nafisa@demo.hr (a number is added only if it is taken)
                    var email = $"{first}@demo.hr".ToLowerInvariant();
                    for (var n = 2; existing.Contains(email); n++) email = $"{first}{n}@demo.hr".ToLowerInvariant();

                    try
                    {
                        var profile = BuildProfile(job, fit);
                        var candidate = new Candidate
                        {
                            FullName = $"{first} {last}",
                            Email = email,
                            Phone = "017" + (10000000 + seed * 7919 % 89999999).ToString("00000000"),
                            Skills = Cut(string.Join(", ", profile.Skills), 480),
                            ExperienceYears = profile.Years
                        };
                        await _candidates.AddCandidateAsync(candidate);
                        existing.Add(email);

                        // Save the CV exactly like an uploaded file.
                        var bytes = BuildCvDocx(candidate, job, profile);
                        Directory.CreateDirectory(ResumeStorage.Folder(_env));
                        var stored = Guid.NewGuid().ToString("N") + ".docx";
                        await File.WriteAllBytesAsync(ResumeStorage.FullPath(_env, stored), bytes);
                        await _candidates.SetResumeAsync(candidate.CandidateId, stored, $"CV_{first}_{last}.docx");

                        await _applications.ApplyAsync(job.JobOpeningId, candidate.CandidateId, profile.CoverLetter);
                        added++;
                    }
                    catch (BusinessException ex)
                    {
                        skipped++;
                        notes.Add($"{job.Title}: {ex.Message}");
                    }
                }
            }
            return (added, skipped, notes);
        }

        // ---------- what goes into each CV ----------

        private record Profile(int Years, List<string> Skills, List<string> Experience, string Degree, string Field, string Summary, string CoverLetter);

        private static readonly Regex DegreeWords = new(@"\b(bba|mba|bsc|b\.sc|msc|m\.sc|ba|ma|bss|degree|graduate|student|hsc|ssc|diploma|bachelor|master)\b", RegexOptions.IgnoreCase);
        private static readonly Regex YearWords = new(@"\b\d+\s*\+?\s*(-\s*\d+\s*)?(years?|yrs?)\b", RegexOptions.IgnoreCase);

        private static Profile BuildProfile(JobOpening job, Fit fit)
        {
            var reqs = (job.Requirements ?? "")
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(r => r.Trim().TrimStart('-', '•', '*', ' ').Trim().TrimEnd('.'))
                .Where(r => r.Length > 1).ToList();
            // Split the requirements: degree lines, "x years" lines, and real skills (comma lists become separate skills).
            var degreeReqs = reqs.Where(r => DegreeWords.IsMatch(r)).ToList();
            var skillReqs = reqs.Except(degreeReqs).Where(r => !YearWords.IsMatch(r) || r.Split(' ').Length > 4)
                .Select(r => YearWords.Replace(r, "").Replace(" of experience", "").Replace(" experience", "").Trim(' ', ',', '-'))
                .SelectMany(r => r.Contains(',') ? r.Split(',') : new[] { r })
                .Select(r => r.Trim()).Where(r => r.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var field = FieldOf(job);
            var askedYears = Regex.Matches(job.Requirements + " " + job.Description, @"(\d+)\s*\+?\s*(?:-\s*\d+\s*)?(?:years?|yrs?)", RegexOptions.IgnoreCase)
                .Select(m => int.Parse(m.Groups[1].Value)).Where(y => y < 30).DefaultIfEmpty(0).Max();
            var isIntern = job.EmploymentType.Contains("Intern", StringComparison.OrdinalIgnoreCase) || job.Title.Contains("Intern", StringComparison.OrdinalIgnoreCase);

            if (fit == Fit.Weak)
            {
                var other = field == "IT" ? "Arts" : "IT";
                return new Profile(0, OtherSkills[other].ToList(), new List<string> { OtherWork[other] }, Degrees[other], other,
                    $"Fresh graduate interested in {OtherWork[other].Split(" at ")[0].ToLower()}.",
                    $"I would like to apply for {job.Title}. I am a quick learner.");
            }

            var years = isIntern ? 0 : fit == Fit.Perfect ? Math.Max(askedYears + 2, 4) : Math.Max(askedYears - 1, 1);
            var skills = (fit == Fit.Perfect ? skillReqs : skillReqs.Take(Math.Max(1, skillReqs.Count / 2))).ToList();
            skills.AddRange(FieldSkills[field].Take(fit == Fit.Perfect ? 4 : 2));
            skills = skills.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var company = field switch { "IT" => "BrainStation Tech Ltd.", "HR" => "Square Group (HR Division)", "Accounts" => "ACI Limited (Finance)", "Sales" => "Pran-RFL Group", _ => "Summit Holdings Ltd." };
            var baseTitle = Regex.Replace(job.Title, @"^(Senior|Junior|Sr\.?|Jr\.?)\s+", "", RegexOptions.IgnoreCase).Split(" (")[0].Split(" - ")[0];
            var yearText = years == 1 ? "1 year" : $"{years} years";
            var experience = new List<string>();
            if (years > 0)
            {
                var role = fit == Fit.Perfect ? baseTitle : "Junior " + baseTitle;
                experience.Add($"{role} at {company} ({DateTime.Today.Year - years} – Present, {yearText})");
                experience.AddRange(skills.Take(fit == Fit.Perfect ? 5 : 2).Select(k => $"Used {k} in daily work and delivered tasks on time."));
                experience.AddRange(SentencesOf(job.Description).Take(fit == Fit.Perfect ? 3 : 1).Select(x => x.TrimEnd('.') + "."));
                if (fit == Fit.Perfect) experience.Add("Received \"Best Performer of the Year\" award for quality of work.");
            }
            else
            {
                experience.Add($"Internship / academic project related to {baseTitle} (6 months)");
                experience.AddRange(skills.Take(2).Select(k => $"Practised {k} in the project."));
            }

            var degree = Degrees[field] + (fit == Fit.Perfect && degreeReqs.Count > 0 ? $" (meets: {string.Join("; ", degreeReqs)})" : "");
            var summary = fit == Fit.Perfect
                ? $"{baseTitle} with {(years > 0 ? yearText + " of" : "strong practical")} experience. Strong in {Cut(string.Join(", ", skills.Take(6)), 250)}."
                : $"{(years > 0 ? yearText + " of experience" : "Entry-level")} in {field}, looking to grow as a {baseTitle}.";
            var cover = fit == Fit.Perfect
                ? $"Dear Hiring Manager, I am applying for the {job.Title} position. I meet all listed requirements and have {yearText} of directly relevant experience."
                : $"Dear Hiring Manager, I am applying for the {job.Title} position and I am keen to learn the remaining skills.";
            return new Profile(years, skills, experience, degree, field, summary, cover);
        }

        private static string FieldOf(JobOpening job)
        {
            var t = (job.Title + " " + job.Department?.Name + " " + job.Description).ToLowerInvariant();
            if (Regex.IsMatch(t, @"developer|software|\.net|engineer|qa|test|frontend|backend|it\b|information technology|programmer|data")) return "IT";
            if (Regex.IsMatch(t, @"\bhr\b|human resource|recruit|payroll officer|talent")) return "HR";
            if (Regex.IsMatch(t, @"account|finance|payroll|audit|tax")) return "Accounts";
            if (Regex.IsMatch(t, @"sales|marketing|customer|business development|digital")) return "Sales";
            return "Admin";
        }

        private static readonly Dictionary<string, string> Degrees = new()
        {
            ["IT"] = "B.Sc. in Computer Science and Engineering, CGPA 3.70 / 4.00",
            ["HR"] = "MBA in Human Resource Management, CGPA 3.65 / 4.00",
            ["Accounts"] = "BBA in Accounting & Information Systems, CGPA 3.60 / 4.00",
            ["Sales"] = "BBA in Marketing, CGPA 3.55 / 4.00",
            ["Admin"] = "BBA in Management, CGPA 3.50 / 4.00",
            ["Arts"] = "BFA in Fine Arts, CGPA 3.20 / 4.00"
        };

        private static readonly Dictionary<string, string[]> FieldSkills = new()
        {
            ["IT"] = new[] { "C#", "ASP.NET Core", "SQL Server", "Git", "REST APIs", "Unit testing" },
            ["HR"] = new[] { "Recruitment & onboarding", "HRIS", "Bangladesh Labour Law", "MS Excel", "Payroll support", "Employee relations" },
            ["Accounts"] = new[] { "Tally / ERP", "Bank reconciliation", "VAT & tax", "MS Excel (advanced)", "Financial reporting", "Payroll" },
            ["Sales"] = new[] { "B2B sales", "Negotiation", "CRM", "Facebook & Google Ads", "Market research", "Customer service" },
            ["Admin"] = new[] { "Office management", "Vendor management", "MS Office", "Record keeping", "Scheduling", "Procurement" }
        };

        private static readonly Dictionary<string, string[]> OtherSkills = new()
        {
            ["IT"] = new[] { "Python basics", "HTML", "Photoshop" },
            ["Arts"] = new[] { "Sketching", "Photoshop", "Illustrator", "Painting" }
        };

        private static readonly Dictionary<string, string> OtherWork = new()
        {
            ["IT"] = "Freelance website design at Fiverr (1 year)",
            ["Arts"] = "Graphic design at a local print shop (1 year)"
        };

        private static IEnumerable<string> SentencesOf(string? text) =>
            Regex.Split(text ?? "", @"(?<=[.!?])\s+|\n").Select(s => s.Trim().TrimStart('-', '•', ' ')).Where(s => s.Length > 15);

        
        private static string Cut(string s, int max) => s.Length <= max ? s : s[..max];

        // ---------- .docx writer (Office Open XML = zip with three small XML files) ----------

        private static byte[] BuildCvDocx(Candidate c, JobOpening job, Profile p)
        {
            var body = new StringBuilder();
            void Para(string text, bool bold = false, int halfPoints = 22)
            {
                body.Append("<w:p><w:r><w:rPr>").Append(bold ? "<w:b/>" : "").Append($"<w:sz w:val=\"{halfPoints}\"/></w:rPr>")
                    .Append("<w:t xml:space=\"preserve\">").Append(WebUtility.HtmlEncode(text)).Append("</w:t></w:r></w:p>");
            }
            Para(c.FullName, true, 36);
            Para($"{c.Email} | {c.Phone} | Dhaka, Bangladesh");
            Para("CAREER SUMMARY", true, 26); Para(p.Summary);
            Para("WORK EXPERIENCE", true, 26);
            foreach (var e in p.Experience) Para("• " + e);
            Para("SKILLS", true, 26);
            foreach (var s in p.Skills) Para("• " + s);
            Para("EDUCATION", true, 26); Para(p.Degree);
            Para("Higher Secondary Certificate (HSC), Dhaka Board, GPA 5.00 / 5.00");
            Para("LANGUAGES", true, 26); Para("Bangla (native), English (professional)");
            Para("REFERENCES", true, 26); Para("Available on request.");

            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                void Add(string name, string xml)
                {
                    using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                    w.Write(xml);
                }
                Add("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>");
                Add("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
                Add("word/document.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>" + body + "</w:body></w:document>");
            }
            return ms.ToArray();
        }
    }
}
