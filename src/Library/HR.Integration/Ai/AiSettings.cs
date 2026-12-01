namespace HR.Integration.Ai
{
    public static class AiProviders
    {
        public const string Gemini = "Gemini";   // Google – free tier (aistudio.google.com)
        public const string Claude = "Claude";   // Anthropic – paid (console.anthropic.com)
        public static readonly string[] All = { Gemini, Claude };

        public static string DefaultModel(string provider) =>
            provider == Claude ? "claude-sonnet-4-5" : "gemini-2.5-flash";
    }

    // "Ai" section of appsettings.json (or the AI settings page).
    public class AiSettings
    {
        public bool Enabled { get; set; }

        // Gemini (free) or Claude (paid).
        public string Provider { get; set; } = AiProviders.Gemini;

        // API key of the selected provider.
        public string ApiKey { get; set; } = string.Empty;

        public string Model { get; set; } = AiProviders.DefaultModel(AiProviders.Gemini);

        public int MaxTokens { get; set; } = 2000;

        public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Model);
    }
}
