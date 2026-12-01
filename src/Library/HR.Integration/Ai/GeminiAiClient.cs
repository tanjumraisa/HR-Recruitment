using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HR.Integration.Ai
{
    // Calls the Google Gemini API (generateContent) with plain HttpClient – no extra NuGet package.
    // Gemini can read PDF files directly, so CVs are sent as they are. A free API key is available
    // at aistudio.google.com.
    // Thrown when the model is overloaded or rate limited, so another model can be tried.
    public class AiBusyException : AiException
    {
        public AiBusyException(string message) : base(message) { }
    }

    public class GeminiAiClient : IAiClient
    {
        private const string BaseUrl = "https://generativelanguage.googleapis.com/v1beta/models/";
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(120) };
        private readonly AiSettings _settings;

        public GeminiAiClient(AiSettings settings)
        {
            _settings = settings;
        }

        public bool IsEnabled => _settings.IsConfigured;
        public string Model => _settings.Model;

        // Uses the chosen model; when it is busy, automatically tries other Flash models this key may use.
        public async Task<string> CompleteAsync(string system, string prompt, AiDocument? document = null, CancellationToken cancellationToken = default)
        {
            if (!IsEnabled) throw new AiException("The AI assistant is switched off. Enter the API key on the AI settings page.");
            try
            {
                return await CompleteWithModelAsync(_settings.Model.Trim(), system, prompt, document, cancellationToken);
            }
            catch (AiBusyException first)
            {
                List<(string Id, string Name)> models;
                try { models = await ListModelsAsync(cancellationToken); }
                catch (AiException) { throw first; }

                var backups = models.Select(m => m.Id)
                    .Where(id => !id.Equals(_settings.Model.Trim(), StringComparison.OrdinalIgnoreCase)
                                 && id.Contains("flash", StringComparison.OrdinalIgnoreCase)
                                 && !id.Contains("preview", StringComparison.OrdinalIgnoreCase)
                                 && !id.Contains("exp", StringComparison.OrdinalIgnoreCase)
                                 && !id.Contains("live", StringComparison.OrdinalIgnoreCase)
                                 && !id.Contains("audio", StringComparison.OrdinalIgnoreCase))
                    .Take(3).ToList();
                foreach (var id in backups)
                {
                    try { return await CompleteWithModelAsync(id, system, prompt, document, cancellationToken, retries: false); }
                    catch (AiException) { /* try the next model */ }
                }
                throw first;
            }
        }

        private async Task<string> CompleteWithModelAsync(string modelId, string system, string prompt, AiDocument? document, CancellationToken cancellationToken, bool retries = true)
        {

            var parts = new JsonArray();
            if (document != null)
            {
                parts.Add(new JsonObject
                {
                    ["inline_data"] = new JsonObject
                    {
                        ["mime_type"] = document.MediaType,
                        ["data"] = Convert.ToBase64String(document.Content)
                    }
                });
            }
            parts.Add(new JsonObject { ["text"] = prompt });

            var body = new JsonObject
            {
                ["system_instruction"] = new JsonObject { ["parts"] = new JsonArray { new JsonObject { ["text"] = system } } },
                ["contents"] = new JsonArray { new JsonObject { ["role"] = "user", ["parts"] = parts } },
                // Newer Gemini models "think" before answering and that also uses output tokens, so leave room.
                ["generationConfig"] = new JsonObject { ["maxOutputTokens"] = Math.Max(_settings.MaxTokens, 8192), ["temperature"] = 0.3 }
            };

            var url = BaseUrl + Uri.EscapeDataString(modelId) + ":generateContent";
            var payload = body.ToJsonString();

            // Free models are sometimes busy (503) or rate limited (429): wait and try again automatically.
            int[] waits = retries ? new[] { 2, 5, 10 } : Array.Empty<int>();
            string json = string.Empty;
            for (var attempt = 0; ; attempt++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
                request.Headers.Add("x-goog-api-key", _settings.ApiKey.Trim());

                HttpResponseMessage response;
                try
                {
                    response = await Http.SendAsync(request, cancellationToken);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
                {
                    if (attempt < waits.Length) { await Task.Delay(TimeSpan.FromSeconds(waits[attempt]), cancellationToken); continue; }
                    throw new AiException("Could not reach the AI service. Check the internet connection.", ex);
                }

                using (response)
                {
                    json = await response.Content.ReadAsStringAsync(cancellationToken);
                    if (response.IsSuccessStatusCode) break;

                    var code = (int)response.StatusCode;
                    if ((code == 503 || code == 429 || code == 500) && attempt < waits.Length)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(waits[attempt]), cancellationToken);
                        continue;
                    }

                    var message = TryReadError(json) ?? response.ReasonPhrase ?? "unknown error";
                    if (code == 503 || code == 429)
                        throw new AiBusyException(code == 503
                            ? "AI service error (503): the free Gemini models are very busy right now. Please try again in a few minutes."
                            : "AI service error (429): free limit reached for now – wait a minute and try again.");
                    throw new AiException($"AI service error ({code}): {message}");
                }
            }

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            {
                var reason = root.TryGetProperty("promptFeedback", out var fb) && fb.TryGetProperty("blockReason", out var br) ? br.GetString() : null;
                throw new AiException("The AI returned no answer" + (reason != null ? $" (blocked: {reason})." : "."));
            }

            var sb = new StringBuilder();
            var first = candidates[0];
            if (first.TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var outParts))
            {
                foreach (var p in outParts.EnumerateArray())
                {
                    // Skip the model's internal "thought" parts, keep the answer text.
                    if (p.TryGetProperty("thought", out var th) && th.ValueKind == JsonValueKind.True) continue;
                    if (p.TryGetProperty("text", out var t)) sb.Append(t.GetString());
                }
            }
            if (sb.Length == 0)
            {
                var finish = first.TryGetProperty("finishReason", out var fr) ? fr.GetString() : null;
                throw new AiException("The AI returned an empty answer" + (finish != null ? $" ({finish})." : "."));
            }
            return sb.ToString();
        }

        // Models this API key may use for text generation (ListModels), newest first by name.
        public async Task<List<(string Id, string Name)>> ListModelsAsync(CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_settings.ApiKey)) throw new AiException("Save the API key first.");
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000");
            request.Headers.Add("x-goog-api-key", _settings.ApiKey.Trim());
            HttpResponseMessage response;
            try { response = await Http.SendAsync(request, cancellationToken); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                throw new AiException("Could not reach the AI service. Check the internet connection.", ex);
            }
            using (response)
            {
                var json = await response.Content.ReadAsStringAsync(cancellationToken);
                if (!response.IsSuccessStatusCode)
                    throw new AiException($"AI service error ({(int)response.StatusCode}): {TryReadError(json) ?? response.ReasonPhrase}");

                var list = new List<(string Id, string Name)>();
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("models", out var models)) return list;
                foreach (var m in models.EnumerateArray())
                {
                    var methods = m.TryGetProperty("supportedGenerationMethods", out var sm)
                        ? sm.EnumerateArray().Select(x => x.GetString()).ToList() : new List<string?>();
                    if (!methods.Contains("generateContent")) continue;
                    var id = (m.GetProperty("name").GetString() ?? "").Replace("models/", "");
                    if (!id.StartsWith("gemini", StringComparison.OrdinalIgnoreCase) || id.Contains("embedding") || id.Contains("image") || id.Contains("tts")) continue;
                    var name = m.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? id : id;
                    list.Add((id, name));
                }
                return list.OrderByDescending(x => x.Id, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }

        private static string? TryReadError(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                return doc.RootElement.GetProperty("error").GetProperty("message").GetString();
            }
            catch
            {
                return null;
            }
        }
    }
}
