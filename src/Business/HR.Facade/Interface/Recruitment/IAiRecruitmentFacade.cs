using HR.Entities;

namespace HR.Facade.Interface
{
    public record AiJobDescription(string Description, string Requirements);

    // AI Recruitment Assistant: CV screening with match score, interview questions and job description writing.
    public interface IAiRecruitmentFacade
    {
        bool IsEnabled { get; }

        // Reads the application (job + candidate + CV) and saves a new AiScreening.
        Task<AiScreening> ScreenAsync(int applicationId, byte[]? resume, string? resumeFileName);

        Task<AiScreening?> GetLatestAsync(int applicationId);

        Task<Dictionary<int, AiScreening>> GetLatestForAllAsync();

        Task<AiJobDescription> WriteJobDescriptionAsync(string title, string? department, string? employmentType, string? notes);
    }
}
