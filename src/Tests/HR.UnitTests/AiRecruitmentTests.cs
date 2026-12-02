using System.IO.Compression;
using System.Text;
using HR.Entities;
using HR.Facade.Implementation;
using HR.Framework;
using HR.Integration.Ai;

namespace HR.UnitTests
{
    // AI Recruitment Assistant with a fake AI, so the tests need no internet or API key.
    public class AiRecruitmentTests
    {
        private readonly FakeAiClient _ai = new();
        private readonly FakeApplicationRepo _applications = new();
        private readonly FakeAiScreeningRepo _screenings = new();
        private readonly AiRecruitmentFacade _facade;

        public AiRecruitmentTests()
        {
            _applications.AddAsync(new JobApplication
            {
                JobOpeningId = 1, CandidateId = 1, CoverLetter = "I like .NET.",
                JobOpening = new JobOpening { Title = "Junior .NET Developer", Description = "Build web apps", Requirements = "C#, ASP.NET Core, SQL Server" },
                Candidate = new Candidate { FullName = "Arif Rahman", ExperienceYears = 2, Skills = "C#, ASP.NET Core" }
            }).Wait();
            _facade = new AiRecruitmentFacade(_ai, _applications, _screenings);
        }

        [Fact]
        public async Task Screening_reads_the_ai_answer_and_saves_it()
        {
            _ai.Answer = "Here is the result:\n```json\n{\"score\": 87, \"recommendation\": \"Strong match\", \"summary\": \"Good fit.\", " +
                         "\"strengths\": [\"C#\", \"SQL Server\"], \"missing_skills\": [\"Azure\"], \"interview_questions\": [\"Q1?\", \"Q2?\"]}\n```";

            var result = await _facade.ScreenAsync(1, null, null);

            Assert.Equal(87, result.MatchScore);
            Assert.Equal("Strong match", result.Recommendation);
            Assert.Equal("C#\nSQL Server", result.Strengths);
            Assert.Equal("Azure", result.MissingSkills);
            Assert.Single(_screenings.Rows);
            Assert.False(result.UsedResume);
        }

        [Fact]
        public async Task Prompt_contains_job_requirements_and_candidate_profile()
        {
            _ai.Answer = "{\"score\": 50}";

            await _facade.ScreenAsync(1, null, null);

            Assert.Contains("Junior .NET Developer", _ai.LastPrompt);
            Assert.Contains("C#, ASP.NET Core, SQL Server", _ai.LastPrompt);
            Assert.Contains("Arif Rahman", _ai.LastPrompt);
        }

        [Theory]
        [InlineData(150, 100)]
        [InlineData(-20, 0)]
        public async Task Score_is_kept_between_0_and_100(int aiScore, int expected)
        {
            _ai.Answer = $"{{\"score\": {aiScore}}}";

            var result = await _facade.ScreenAsync(1, null, null);

            Assert.Equal(expected, result.MatchScore);
        }

        [Fact]
        public async Task Missing_recommendation_is_worked_out_from_the_score()
        {
            _ai.Answer = "{\"score\": 30}";

            var result = await _facade.ScreenAsync(1, null, null);

            Assert.Equal("Weak match", result.Recommendation);
        }

        [Fact]
        public async Task Empty_or_gibberish_cv_gets_zero_and_insufficient_information()
        {
            _ai.Answer = "{\"cv_quality\": \"invalid\", \"score\": 10, \"recommendation\": \"Weak match\"}";

            var result = await _facade.ScreenAsync(1, null, null);

            Assert.Equal(0, result.MatchScore);
            Assert.Equal("Insufficient information", result.Recommendation);
        }

        [Fact]
        public async Task Recommendation_always_follows_the_score_band()
        {
            _ai.Answer = "{\"score\": 70, \"recommendation\": \"Possible match\"}";   // AI wording disagrees with the band

            var result = await _facade.ScreenAsync(1, null, null);

            Assert.Equal("Good match", result.Recommendation);   // 65-79 = Good match
        }

        [Fact]
        public async Task Unreadable_ai_answer_gives_a_clear_error()
        {
            _ai.Answer = "Sorry, I cannot help with that.";

            var ex = await Assert.ThrowsAsync<BusinessException>(() => _facade.ScreenAsync(1, null, null));
            Assert.Contains("could not be read", ex.Message);
        }

        [Fact]
        public async Task Pdf_cv_is_sent_to_the_ai_as_a_document()
        {
            _ai.Answer = "{\"score\": 70}";
            var pdf = Encoding.ASCII.GetBytes("%PDF-1.4 demo");

            var result = await _facade.ScreenAsync(1, pdf, "cv.pdf");

            Assert.True(result.UsedResume);
            Assert.NotNull(_ai.LastDocument);
            Assert.Equal("application/pdf", _ai.LastDocument!.MediaType);
        }

        [Fact]
        public async Task Job_description_writer_returns_description_and_bullet_requirements()
        {
            _ai.Answer = "{\"description\": \"Build APIs.\", \"requirements\": [\"BSc in CSE\", \"- 2 years .NET\"]}";

            var jd = await _facade.WriteJobDescriptionAsync("Junior .NET Developer", "IT", "Full-time", null);

            Assert.Equal("Build APIs.", jd.Description);
            Assert.Equal("- BSc in CSE\n- 2 years .NET", jd.Requirements);
        }

        [Fact]
        public async Task Job_description_needs_a_title()
        {
            await Assert.ThrowsAsync<BusinessException>(() => _facade.WriteJobDescriptionAsync("", null, null, null));
        }

        [Fact]
        public void Docx_cv_text_is_extracted()
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                using var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open());
                w.Write("<w:document><w:body><w:p><w:r><w:t>Arif Rahman</w:t></w:r></w:p><w:p><w:r><w:t>Skills: C# &amp; SQL</w:t></w:r></w:p></w:body></w:document>");
            }

            var text = DocumentText.FromDocx(ms.ToArray());

            Assert.Contains("Arif Rahman", text);
            Assert.Contains("Skills: C# & SQL", text);
        }
    }
}
