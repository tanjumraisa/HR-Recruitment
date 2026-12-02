using System.Text.Json;

namespace HR.Web.UI.Services
{
    // Online-apply settings of the public job board (Google Apps Script web-app URL + secret key).
    // Saved in App_Data/jobboard-settings.json, which is in .gitignore, so the secret key never goes to GitHub.
    public class JobBoardSettings
    {
        public string? FormEndpoint { get; set; }
        public string? FormKey { get; set; }
        public DateTime? LastImport { get; set; }
        public bool IsConfigured => !string.IsNullOrWhiteSpace(FormEndpoint) && !string.IsNullOrWhiteSpace(FormKey);
    }

    public static class JobBoardSettingsStore
    {
        private static readonly object Gate = new();
        private static string PathOf(IWebHostEnvironment env) => Path.Combine(env.ContentRootPath, "App_Data", "jobboard-settings.json");

        public static JobBoardSettings Load(IWebHostEnvironment env)
        {
            lock (Gate)
            {
                var path = PathOf(env);
                if (!File.Exists(path)) return new JobBoardSettings();
                try { return JsonSerializer.Deserialize<JobBoardSettings>(File.ReadAllText(path)) ?? new JobBoardSettings(); }
                catch (JsonException) { return new JobBoardSettings(); }
            }
        }

        public static void Save(IWebHostEnvironment env, JobBoardSettings settings)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PathOf(env))!);
                File.WriteAllText(PathOf(env), JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
            }
        }
    }
}
