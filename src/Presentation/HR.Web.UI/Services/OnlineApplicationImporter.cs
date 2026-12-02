using System.Net.Http.Json;
using System.Text.Json.Serialization;
using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using HR.Web.UI.Helpers;

namespace HR.Web.UI.Services
{
    // Brings applications from the public job board into HRMS.
    // Job seeker -> form on GitHub Pages -> Google Sheet + Drive (free, online 24/7)
    // HRMS -> reads the new rows -> creates / updates the Candidate, saves the CV, creates the JobApplication
    //      -> marks the row "Imported" so it is never imported twice.
    // The normal business rules still apply (job must be open, deadline, one application per candidate per job).
    public class OnlineApplicationImporter
    {
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
        private readonly IWebHostEnvironment _env;
        private readonly ICandidateFacade _candidates;
        private readonly IJobApplicationFacade _applications;

        public OnlineApplicationImporter(IWebHostEnvironment env, ICandidateFacade candidates, IJobApplicationFacade applications)
        {
            _env = env;
            _candidates = candidates;
            _applications = applications;
        }

        public record Result(int Imported, int Skipped, List<string> Notes);

        private class Row
        {
            [JsonPropertyName("id")] public string Id { get; set; } = "";
            [JsonPropertyName("jobId")] public int JobId { get; set; }
            [JsonPropertyName("jobTitle")] public string? JobTitle { get; set; }
            [JsonPropertyName("name")] public string Name { get; set; } = "";
            [JsonPropertyName("email")] public string Email { get; set; } = "";
            [JsonPropertyName("phone")] public string? Phone { get; set; }
            [JsonPropertyName("experience")] public decimal Experience { get; set; }
            [JsonPropertyName("skills")] public string? Skills { get; set; }
            [JsonPropertyName("coverLetter")] public string? CoverLetter { get; set; }
            [JsonPropertyName("cvFileName")] public string? CvFileName { get; set; }
            [JsonPropertyName("cvBase64")] public string? CvBase64 { get; set; }
        }

        private class ListAnswer
        {
            [JsonPropertyName("ok")] public bool Ok { get; set; }
            [JsonPropertyName("error")] public string? Error { get; set; }
            [JsonPropertyName("items")] public List<Row> Items { get; set; } = new();
        }

        public async Task<Result> ImportAsync()
        {
            var settings = JobBoardSettingsStore.Load(_env);
            if (!settings.IsConfigured) throw new BusinessException("Online apply is not set up yet (Job openings -> Online apply settings).");

            var url = settings.FormEndpoint!.Trim();
            var key = Uri.EscapeDataString(settings.FormKey!.Trim());
            ListAnswer? answer;
            try { answer = await Http.GetFromJsonAsync<ListAnswer>($"{url}?action=list&key={key}"); }
            catch (Exception ex) { throw new BusinessException("Could not reach the online form (Google Apps Script): " + ex.Message); }
            if (answer == null || !answer.Ok) throw new BusinessException("The online form refused the request: " + (answer?.Error ?? "no answer") + ". Check the URL and secret key.");

            var imported = 0; var skipped = 0; var notes = new List<string>();
            foreach (var r in answer.Items)
            {
                try
                {
                    var email = r.Email.Trim().ToLowerInvariant();
                    var candidate = (await _candidates.GetCandidatesAsync()).FirstOrDefault(c => c.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
                    if (candidate == null)
                    {
                        candidate = new Candidate
                        {
                            FullName = r.Name.Trim(), Email = email, Phone = r.Phone?.Trim(),
                            Skills = r.Skills?.Trim(), ExperienceYears = (int)Math.Clamp(Math.Round(r.Experience), 0, 60)
                        };
                        await _candidates.AddCandidateAsync(candidate);
                    }

                    // CV: same safety rules as the careers portal (PDF/DOCX by content, max 5 MB, stored outside wwwroot).
                    if (!string.IsNullOrEmpty(r.CvBase64))
                    {
                        var bytes = Convert.FromBase64String(r.CvBase64);
                        var isPdf = bytes.Length > 4 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46;
                        var isDocx = bytes.Length > 2 && bytes[0] == 0x50 && bytes[1] == 0x4B;
                        if ((isPdf || isDocx) && bytes.Length <= ResumeStorage.MaxBytes)
                        {
                            Directory.CreateDirectory(ResumeStorage.Folder(_env));
                            var stored = Guid.NewGuid().ToString("N") + (isPdf ? ".pdf" : ".docx");
                            await File.WriteAllBytesAsync(ResumeStorage.FullPath(_env, stored), bytes);
                            ResumeStorage.Delete(_env, candidate.ResumePath);
                            var original = Path.GetFileName(r.CvFileName ?? stored);
                            await _candidates.SetResumeAsync(candidate.CandidateId, stored, original.Length > 150 ? original[^150..] : original);
                        }
                    }

                    await _applications.ApplyAsync(r.JobId, candidate.CandidateId,
                        "[Applied online via public job board]\n" + (r.CoverLetter ?? ""));
                    imported++;
                }
                catch (BusinessException ex)
                {
                    skipped++;
                    notes.Add($"{r.Name} ({r.JobTitle}): {ex.Message}");
                }

                // Mark the row as handled (imported or rejected by a rule) so it is not read again.
                try { await Http.GetAsync($"{url}?action=mark&key={key}&id={Uri.EscapeDataString(r.Id)}"); } catch { /* next import retries */ }
            }

            settings.LastImport = DateTime.Now;
            JobBoardSettingsStore.Save(_env, settings);
            return new Result(imported, skipped, notes);
        }
    }
}
