using System.Text.Json;
using HR.Integration.Ai;
using Microsoft.AspNetCore.DataProtection;

namespace HR.Web.UI.Services
{
    // Saves the AI settings entered on the "AI settings" page to App_Data/ai-settings.json.
    // Provider, model and API key; the API key is encrypted with ASP.NET Core Data Protection.
    public class AiSettingsStore
    {
        private readonly string _path;
        private readonly IDataProtector _protector;

        public AiSettingsStore(IWebHostEnvironment env, IDataProtectionProvider protection)
        {
            _path = Path.Combine(env.ContentRootPath, "App_Data", "ai-settings.json");
            _protector = protection.CreateProtector("HR.Ai.ApiKey");
        }

        private class Saved
        {
            public bool Enabled { get; set; }
            public string Provider { get; set; } = string.Empty;
            public string ProtectedApiKey { get; set; } = string.Empty;
            public string Model { get; set; } = string.Empty;
            public int MaxTokens { get; set; }
        }

        public void LoadInto(AiSettings target)
        {
            if (!File.Exists(_path)) return;
            var s = JsonSerializer.Deserialize<Saved>(File.ReadAllText(_path));
            if (s == null) return;
            target.Enabled = s.Enabled;
            if (!string.IsNullOrWhiteSpace(s.Provider)) target.Provider = s.Provider;
            if (!string.IsNullOrWhiteSpace(s.Model)) target.Model = s.Model;
            if (s.MaxTokens > 0) target.MaxTokens = s.MaxTokens;
            try { target.ApiKey = string.IsNullOrEmpty(s.ProtectedApiKey) ? string.Empty : _protector.Unprotect(s.ProtectedApiKey); }
            catch { target.ApiKey = string.Empty; }
        }

        public void Save(AiSettings source)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var s = new Saved
            {
                Enabled = source.Enabled,
                Provider = source.Provider,
                ProtectedApiKey = string.IsNullOrEmpty(source.ApiKey) ? string.Empty : _protector.Protect(source.ApiKey),
                Model = source.Model,
                MaxTokens = source.MaxTokens
            };
            File.WriteAllText(_path, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
