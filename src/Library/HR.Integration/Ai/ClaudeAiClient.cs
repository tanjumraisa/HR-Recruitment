using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HR.Integration.Ai
{
    // Calls the Anthropic Messages API (Claude) with plain HttpClient – no extra NuGet package.
    // Claude can read PDF files directly, so CVs are sent as they are.
    public class ClaudeAiClient : IAiClient
    {
        private const string Endpoint = "https://api.anthropic.com/v1/messages";
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(120) };
        private readonly AiSettings _settings;

        public ClaudeAiClient(AiSettings settings)
        {
            _settings = settings;
        }

        public bool IsEnabled => _settings.IsConfigured;
        public string Model => _settings.Model;

        public async Task<string> CompleteAsync(string system, string prompt, AiDocument? document = null, CancellationToken cancellationToken = default)
        {
            if (!IsEnabled) throw new AiException("The AI assistant is switched off. Enter the API key on the AI settings page.");

            var content = new JsonArray();
            if (document != null)
            {
                content.Add(new JsonObject
                {
                    ["type"] = "document",
                    ["source"] = new JsonObject
                    {
                        ["type"] = "base64",
                        ["media_type"] = document.MediaType,
                        ["data"] = Convert.ToBase64String(document.Content)
                    }
                });
            }
            content.Add(new JsonObject { ["type"] = "text", ["text"] = prompt });

            var body = new JsonObject
            {
                ["model"] = _settings.Model,
                ["max_tokens"] = _settings.MaxTokens,
                ["system"] = system,
                ["messages"] = new JsonArray { new JsonObject { ["role"] = "user", ["content"] = content } }
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
            };
            request.Headers.Add("x-api-key", _settings.ApiKey.Trim());
            request.Headers.Add("anthropic-version", "2023-06-01");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            HttpResponseMessage response;
            try
            {
                response = await Http.SendAsync(request, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                throw new AiException("Could not reach the AI service. Check the internet connection.", ex);
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var message = TryReadError(json) ?? response.ReasonPhrase ?? "unknown error";
                throw new AiException($"AI service error ({(int)response.StatusCode}): {message}");
            }

            using var doc = JsonDocument.Parse(json);
            var sb = new StringBuilder();
            foreach (var block in doc.RootElement.GetProperty("content").EnumerateArray())
            {
                if (block.TryGetProperty("type", out var t) && t.GetString() == "text")
                    sb.Append(block.GetProperty("text").GetString());
            }
            return sb.ToString();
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
