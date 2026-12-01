namespace HR.Integration.Ai
{
    // The IAiClient the rest of the system uses. It forwards each call to the provider
    // chosen on the AI settings page (Gemini or Claude), so switching needs no restart.
    public class AiClientRouter : IAiClient
    {
        private readonly AiSettings _settings;
        private readonly GeminiAiClient _gemini;
        private readonly ClaudeAiClient _claude;

        public AiClientRouter(AiSettings settings)
        {
            _settings = settings;
            _gemini = new GeminiAiClient(settings);
            _claude = new ClaudeAiClient(settings);
        }

        private IAiClient Current => _settings.Provider == AiProviders.Claude ? _claude : _gemini;

        public bool IsEnabled => Current.IsEnabled;
        public string Model => $"{_settings.Provider}: {_settings.Model}";

        public Task<string> CompleteAsync(string system, string prompt, AiDocument? document = null, CancellationToken cancellationToken = default) =>
            Current.CompleteAsync(system, prompt, document, cancellationToken);
    }
}
