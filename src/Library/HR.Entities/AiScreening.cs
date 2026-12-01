using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HR.Entities
{
    // Result of the AI Recruitment Assistant for one job application:
    // match score, recommendation, summary, strengths, missing skills and suggested interview questions.
    [DisplayColumn(nameof(Recommendation))]
    public class AiScreening
    {
        [Key]
        public int AiScreeningId { get; set; }

        [Display(Name = "Application")]
        public int ApplicationId { get; set; }

        [Display(Name = "Match score"), Range(0, 100)]
        public int MatchScore { get; set; }

        // Strong match / Good match / Possible match / Weak match
        [Display(Name = "Recommendation"), Required, StringLength(30)]
        public string Recommendation { get; set; } = string.Empty;

        [Display(Name = "Summary"), StringLength(2000)]
        public string? Summary { get; set; }

        // One item per line.
        [Display(Name = "Strengths"), StringLength(2000)]
        public string? Strengths { get; set; }

        [Display(Name = "Missing skills"), StringLength(2000)]
        public string? MissingSkills { get; set; }

        [Display(Name = "Interview questions"), StringLength(4000)]
        public string? InterviewQuestions { get; set; }

        // True when the CV file itself was read (not only the profile fields).
        [Display(Name = "CV analysed")]
        public bool UsedResume { get; set; }

        [Display(Name = "AI model"), StringLength(60)]
        public string? Model { get; set; }

        [Display(Name = "Screened at")]
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey(nameof(ApplicationId))]
        [System.Text.Json.Serialization.JsonIgnore]
        public virtual JobApplication Application { get; set; } = null!;
    }
}
