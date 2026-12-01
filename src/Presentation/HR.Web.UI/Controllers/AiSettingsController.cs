using System.ComponentModel.DataAnnotations;
using HR.Framework;
using HR.Integration.Ai;
using HR.Web.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HR.Web.UI.Controllers
{
    public class AiSettingsViewModel
    {
        public bool Enabled { get; set; }

        [Required, Display(Name = "AI provider")]
        public string Provider { get; set; } = AiProviders.Gemini;

        [StringLength(300), Display(Name = "API key")]
        public string? ApiKey { get; set; }

        [Required, StringLength(60), Display(Name = "Model")]
        public string Model { get; set; } = AiProviders.DefaultModel(AiProviders.Gemini);

        [Range(500, 8000), Display(Name = "Max answer length (tokens)")]
        public int MaxTokens { get; set; } = 2000;

        public bool HasKey { get; set; }
    }

    // Admin screen for the AI Recruitment Assistant (provider, API key and model). Applies immediately.
    [Authorize(Roles = RoleNames.AdminOnly)]
    public class AiSettingsController : AppController
    {
        private readonly AiSettings _settings;
        private readonly AiSettingsStore _store;
        private readonly IAiClient _ai;

        public AiSettingsController(AiSettings settings, AiSettingsStore store, IAiClient ai)
        {
            _settings = settings;
            _store = store;
            _ai = ai;
        }

        [HttpGet]
        public IActionResult Index() => View(new AiSettingsViewModel
        {
            Enabled = _settings.Enabled,
            Provider = _settings.Provider,
            Model = _settings.Model,
            MaxTokens = _settings.MaxTokens,
            HasKey = !string.IsNullOrEmpty(_settings.ApiKey)
        });

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult Index(AiSettingsViewModel input)
        {
            if (!AiProviders.All.Contains(input.Provider))
                ModelState.AddModelError(nameof(input.Provider), "Please choose a provider.");
            // A different provider needs its own key.
            var providerChanged = input.Provider != _settings.Provider;
            if (input.Enabled && string.IsNullOrWhiteSpace(input.ApiKey) && (string.IsNullOrEmpty(_settings.ApiKey) || providerChanged))
                ModelState.AddModelError(nameof(input.ApiKey), "Please enter the API key.");
            if (!ModelState.IsValid)
            {
                input.HasKey = !string.IsNullOrEmpty(_settings.ApiKey);
                return View(input);
            }

            _settings.Enabled = input.Enabled;
            if (providerChanged && string.IsNullOrWhiteSpace(input.ApiKey)) _settings.ApiKey = string.Empty;
            _settings.Provider = input.Provider;
            if (!string.IsNullOrWhiteSpace(input.ApiKey)) _settings.ApiKey = input.ApiKey.Trim();
            _settings.Model = input.Model.Trim();
            _settings.MaxTokens = input.MaxTokens;
            _store.Save(_settings);
            TempData["Success"] = input.Enabled ? "AI settings saved. The AI assistant is ON." : "AI settings saved. The AI assistant is OFF.";
            return RedirectToAction(nameof(Index));
        }

        // Gemini: the models the saved API key may use (filled into the Model list on the page).
        [HttpGet]
        public async Task<IActionResult> Models()
        {
            try
            {
                var models = await new GeminiAiClient(_settings).ListModelsAsync();
                return Json(new { ok = true, models = models.Select(m => new { id = m.Id, name = m.Name }) });
            }
            catch (AiException ex)
            {
                return Json(new { ok = false, error = ex.Message });
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Test()
        {
            try
            {
                var answer = await _ai.CompleteAsync("You are a helpful assistant.", "Reply with exactly: AI connection OK");
                TempData["Success"] = "AI answered: " + (answer.Length > 120 ? answer[..120] : answer);
            }
            catch (AiException ex)
            {
                TempData["Error"] = ex.Message;
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
