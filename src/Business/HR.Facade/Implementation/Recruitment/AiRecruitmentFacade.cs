using System.Text;
using System.Text.Json;
using HR.DataAccess.Interface;
using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using HR.Integration.Ai;

namespace HR.Facade.Implementation
{
    // Business logic of the AI Recruitment Assistant.
    //  1. CV screening: job requirements + candidate profile + CV -> score 0-100, recommendation,
    //     summary, strengths, missing skills and tailored interview questions (saved in AiScreening).
    //  2. Job description writer: job title + notes -> description and requirements.
    // The AI only advises; HR still decides (status changes stay manual).
    public class AiRecruitmentFacade : IAiRecruitmentFacade
    {
        private readonly IAiClient _ai;
        private readonly IJobApplicationRepository _applications;
        private readonly IAiScreeningRepository _screenings;

        public AiRecruitmentFacade(IAiClient ai, IJobApplicationRepository applications, IAiScreeningRepository screenings)
        {
            _ai = ai;
            _applications = applications;
            _screenings = screenings;
        }

        public bool IsEnabled => _ai.IsEnabled;

        public Task<AiScreening?> GetLatestAsync(int applicationId) => _screenings.GetLatestAsync(applicationId);

        public Task<Dictionary<int, AiScreening>> GetLatestForAllAsync() => _screenings.GetLatestForAllAsync();

        private const string ScreeningSystem =
            "You are an experienced, fair HR recruiter. You compare a candidate with a job opening and give an objective assessment. " +
            "Judge only job-related skills, experience and education. Ignore age, gender, religion, marital status, nationality, photos and other personal traits. " +
            "Answer with ONE JSON object only, no markdown, no extra text.";

        public async Task<AiScreening> ScreenAsync(int applicationId, byte[]? resume, string? resumeFileName)
        {
            var app = await _applications.GetByIdAsync(applicationId)
                      ?? throw new BusinessException("Application not found.");
            var job = app.JobOpening;
            var c = app.Candidate;

            AiDocument? pdf = null;
            var cvText = string.Empty;
            var ext = Path.GetExtension(resumeFileName ?? string.Empty).ToLowerInvariant();
            if (resume is { Length: > 0 })
            {
                if (ext == ".pdf") pdf = new AiDocument(resume, "application/pdf");
                else if (ext == ".docx") cvText = DocumentText.FromDocx(resume);
            }
            // A .docx with no real words (e.g. "hhh") counts as no CV at all.
            var cvWords = System.Text.RegularExpressions.Regex.Matches(cvText, @"\p{L}{3,}").Count;
            if (cvText.Length > 0 && cvWords < 15) cvText = string.Empty;
            var usedResume = pdf != null || cvText.Length > 0;

            var prompt = new StringBuilder();
            prompt.AppendLine("JOB OPENING");
            prompt.AppendLine($"Title: {job.Title}");
            prompt.AppendLine($"Employment type: {job.EmploymentType}");
            prompt.AppendLine($"Description: {job.Description}");
            prompt.AppendLine($"Requirements: {job.Requirements}");
            prompt.AppendLine();
            prompt.AppendLine("CANDIDATE PROFILE");
            prompt.AppendLine($"Name: {c.FullName}");
            prompt.AppendLine($"Years of experience: {c.ExperienceYears}");
            prompt.AppendLine($"Skills: {c.Skills}");
            prompt.AppendLine($"Cover letter: {app.CoverLetter}");
            if (cvText.Length > 0)
            {
                prompt.AppendLine();
                prompt.AppendLine("CV TEXT");
                prompt.AppendLine(cvText);
            }
            else if (pdf != null)
            {
                prompt.AppendLine();
                prompt.AppendLine("The candidate's CV is attached as a PDF.");
            }
            else
            {
                prompt.AppendLine();
                prompt.AppendLine("No CV file is available; use the profile only and mention this in the summary.");
            }
            prompt.AppendLine();
            prompt.AppendLine("SCORING RULES (be strict and realistic, like a careful senior recruiter):");
            prompt.AppendLine("- 85-100: meets almost every requirement, including the required years of experience, with clear evidence.");
            prompt.AppendLine("- 65-84: meets most requirements; one or two gaps (e.g. less experience than asked).");
            prompt.AppendLine("- 45-64: partly fits; several important requirements are missing or not shown.");
            prompt.AppendLine("- 0-44: a different field or most requirements missing.");
            prompt.AppendLine("- Less experience than required must lower the score. A skills list without evidence counts less than real work or projects.");
            prompt.AppendLine("- Without a CV, do not give more than 75, because the claims cannot be checked.");
            prompt.AppendLine("- If the CV is empty, unreadable, random letters / gibberish, or contains no real education, work or skill information, set \"cv_quality\" to \"invalid\" and the score to 0. Never give points for an empty or meaningless CV.");
            prompt.AppendLine("- Give points ONLY for evidence that matches a requirement. Unrelated skills (e.g. 'typing' for an HR role) earn 0.");
            prompt.AppendLine();
            prompt.AppendLine("Return this JSON:");
            prompt.AppendLine("{\"cv_quality\": \"ok\" | \"invalid\",");
            prompt.AppendLine(" \"score\": <integer 0-100, how well the candidate fits the job>,");
            prompt.AppendLine(" \"recommendation\": \"Strong match\" | \"Good match\" | \"Possible match\" | \"Weak match\",");
            prompt.AppendLine(" \"summary\": \"<3-4 sentences for HR>\",");
            prompt.AppendLine(" \"strengths\": [\"<up to 5 short points>\"],");
            prompt.AppendLine(" \"missing_skills\": [\"<up to 5 requirements the candidate does not show>\"],");
            prompt.AppendLine(" \"interview_questions\": [\"<5 questions tailored to this candidate and job>\"]}");

            var answer = await AskAsync(ScreeningSystem, prompt.ToString(), pdf);
            using var json = ParseJson(answer);
            var root = json.RootElement;

            var score = root.TryGetProperty("score", out var s) && s.TryGetInt32(out var v) ? Math.Clamp(v, 0, 100) : 0;
            // Guard rail: an empty / meaningless CV and profile can never get a match score.
            var invalid = string.Equals(Str(root, "cv_quality"), "invalid", StringComparison.OrdinalIgnoreCase)
                          || (!usedResume && string.IsNullOrWhiteSpace(c.Skills) && c.ExperienceYears == 0 && string.IsNullOrWhiteSpace(app.CoverLetter));
            if (invalid) score = 0;
            var screening = new AiScreening
            {
                ApplicationId = applicationId,
                MatchScore = score,
                // The label always follows the score (same score = same label), not the AI's wording.
                Recommendation = invalid ? "Insufficient information" : RecommendationFor(score),
                Summary = Cut(invalid
                    ? "The CV / profile does not contain real education, experience or skill information, so it cannot be matched. Ask the candidate to upload a proper CV. " + Str(root, "summary")
                    : Str(root, "summary"), 2000),
                Strengths = Cut(Lines(root, "strengths"), 2000),
                MissingSkills = Cut(Lines(root, "missing_skills"), 2000),
                InterviewQuestions = Cut(Lines(root, "interview_questions"), 4000),
                UsedResume = usedResume,
                Model = Cut(_ai.Model, 60),
                CreatedAt = DateTime.Now
            };
            await _screenings.AddAsync(screening);
            return screening;
        }

        private const string WriterSystem =
            "You are an HR specialist who writes clear, inclusive job postings for companies in Bangladesh. " +
            "Use simple professional English. Answer with ONE JSON object only, no markdown, no extra text.";

        public async Task<AiJobDescription> WriteJobDescriptionAsync(string title, string? department, string? employmentType, string? notes)
        {
            if (string.IsNullOrWhiteSpace(title)) throw new BusinessException("Please enter the job title first.");

            var prompt = $"Write a job posting.\nJob title: {title}\nDepartment: {department}\nEmployment type: {employmentType}\nExtra notes from HR: {notes}\n\n" +
                         "Return this JSON:\n{\"description\": \"<one short paragraph about the role, then 4-6 key responsibilities, each on a new line starting with '- '>\",\n" +
                         " \"requirements\": [\"<5-8 requirements: education, experience, technical and soft skills>\"]}";

            var answer = await AskAsync(WriterSystem, prompt, null);
            using var json = ParseJson(answer);
            var root = json.RootElement;
            var requirements = Lines(root, "requirements") ?? string.Empty;
            return new AiJobDescription(
                Str(root, "description") ?? string.Empty,
                string.Join("\n", requirements.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(r => "- " + r.TrimStart('-', ' '))));
        }

        // ---------- helpers ----------

        private async Task<string> AskAsync(string system, string prompt, AiDocument? doc)
        {
            try
            {
                return await _ai.CompleteAsync(system, prompt, doc);
            }
            catch (AiException ex)
            {
                throw new BusinessException(ex.Message);
            }
        }

        private static JsonDocument ParseJson(string text)
        {
            var start = text.IndexOf('{');
            var end = text.LastIndexOf('}');
            if (start < 0 || end <= start) throw new BusinessException("The AI answer could not be read. Please try again.");
            try
            {
                return JsonDocument.Parse(text[start..(end + 1)]);
            }
            catch (JsonException)
            {
                throw new BusinessException("The AI answer could not be read. Please try again.");
            }
        }

        private static string? Str(JsonElement root, string name) =>
            root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString()?.Trim() : null;

        private static string? Lines(JsonElement root, string name)
        {
            if (!root.TryGetProperty(name, out var p)) return null;
            if (p.ValueKind == JsonValueKind.String) return p.GetString();
            if (p.ValueKind != JsonValueKind.Array) return null;
            return string.Join("\n", p.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()));
        }

        private static string? Cut(string? s, int max) => s == null ? null : s.Length > max ? s[..max] : s;

        private static string RecommendationFor(int score) =>
            score >= 80 ? "Strong match" : score >= 65 ? "Good match" : score >= 45 ? "Possible match" : "Weak match";
    }
}
