using HR.Entities;
using HR.Web.UI.Helpers;

namespace HR.Web.UI.Services
{
    // Loads a candidate's uploaded CV (App_Data/resumes) so it can be sent to the AI assistant.
    public static class ResumeReader
    {
        public static async Task<(byte[]? Content, string? FileName)> LoadAsync(IWebHostEnvironment env, Candidate candidate)
        {
            if (string.IsNullOrEmpty(candidate.ResumePath)) return (null, null);
            var path = ResumeStorage.FullPath(env, candidate.ResumePath);
            if (!File.Exists(path)) return (null, null);
            return (await File.ReadAllBytesAsync(path), candidate.ResumePath);
        }
    }
}
