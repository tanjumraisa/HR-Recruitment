using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using HR.Web.UI.Helpers;
using HR.Web.UI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HR.Web.UI.Controllers
{
    [Authorize(Roles = RoleNames.Staff)]
    public class CandidatesController : AppController
    {
        private readonly ICandidateFacade _facade;
        private readonly IWebHostEnvironment _env;

        public CandidatesController(ICandidateFacade facade, IWebHostEnvironment env)
        {
            _facade = facade;
            _env = env;
        }

        // HR uploads a CV (PDF / DOCX) for a candidate, e.g. one received by e-mail.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadCv(int id, IFormFile? file)
        {
            var candidate = await _facade.GetCandidateByIdAsync(id);
            if (candidate == null) return NotFound();
            if (file == null || file.Length == 0)
            {
                TempData["Error"] = "Please choose a PDF or DOCX file.";
                return RedirectToAction(nameof(Index));
            }
            try
            {
                var (stored, original) = await ResumeStorage.SaveAsync(_env, file);
                var oldFile = candidate.ResumePath;
                await _facade.SetResumeAsync(id, stored, original);
                ResumeStorage.Delete(_env, oldFile);
                TempData["Success"] = $"CV uploaded for {candidate.FullName}.";
            }
            catch (BusinessException ex)
            {
                TempData["Error"] = ex.Message;
            }
            return RedirectToAction(nameof(Index));
        }

        // Demo helper: short e-mails (first name @demo.hr) and a login for every candidate, password Candidate@123.
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.HrAdmin)]
        public async Task<IActionResult> CreateLogins([FromServices] IUserFacade users)
        {
            try
            {
                var done = await users.CreateCandidateLoginsAsync("candidate123");
                var reset = await users.ResetCandidatePasswordsAsync("candidate123");
                TempData["Success"] = $"{done.Count} login(s) created. Password of all {reset} candidate account(s) is now candidate123.";
            }
            catch (BusinessException ex) { TempData["Error"] = ex.Message; }
            return RedirectToAction(nameof(Index));
        }

        // Demo helper: attaches the sample CVs in App_Data/demo-cvs (file name = candidate name, e.g. Tahmid_Hasan.pdf).
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.HrAdmin)]
        public async Task<IActionResult> AttachDemoCvs()
        {
            var folder = Path.Combine(_env.ContentRootPath, "App_Data", "demo-cvs");
            if (!Directory.Exists(folder))
            {
                TempData["Error"] = "Folder App_Data/demo-cvs was not found.";
                return RedirectToAction(nameof(Index));
            }
            var files = Directory.GetFiles(folder, "*.pdf")
                .ToDictionary(f => Path.GetFileNameWithoutExtension(f).Replace('_', ' ').Trim(), f => f, StringComparer.OrdinalIgnoreCase);
            var count = 0;
            foreach (var c in await _facade.GetCandidatesAsync())
            {
                if (!files.TryGetValue(c.FullName.Trim(), out var source)) continue;
                Directory.CreateDirectory(ResumeStorage.Folder(_env));
                var stored = Guid.NewGuid().ToString("N") + ".pdf";
                System.IO.File.Copy(source, Path.Combine(ResumeStorage.Folder(_env), stored));
                var oldFile = c.ResumePath;
                await _facade.SetResumeAsync(c.CandidateId, stored, Path.GetFileName(source));
                ResumeStorage.Delete(_env, oldFile);
                count++;
            }
            TempData["Success"] = count == 0 ? "No candidate matched a demo CV file name." : $"Demo CVs attached to {count} candidate(s). Now run AI screening again.";
            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Index()
        {
            var items = await _facade.GetCandidatesAsync();
            return View(items);
        }

        [Authorize(Roles = RoleNames.Staff)]
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadLookupsAsync();
            return View("Form", new Candidate());
        }

        [Authorize(Roles = RoleNames.Staff)]
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Candidate model)
        {
            if (ModelState.IsValid)
            {
                try
                {
                    await _facade.AddCandidateAsync(model);
                    TempData["Success"] = "Candidate created.";
                    return RedirectToAction(nameof(Index));
                }
                catch (BusinessException ex)
                {
                    ModelState.AddModelError(string.Empty, ex.Message);
                }
            }
            await LoadLookupsAsync();
            return View("Form", model);
        }

        [Authorize(Roles = RoleNames.Staff)]
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var model = await _facade.GetCandidateByIdAsync(id);
            if (model == null) return NotFound();
            await LoadLookupsAsync();
            return View("Form", model);
        }

        [Authorize(Roles = RoleNames.Staff)]
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(Candidate model)
        {
            if (ModelState.IsValid)
            {
                try
                {
                    if (!await _facade.UpdateCandidateAsync(model)) return NotFound();
                    TempData["Success"] = "Candidate updated.";
                    return RedirectToAction(nameof(Index));
                }
                catch (BusinessException ex)
                {
                    ModelState.AddModelError(string.Empty, ex.Message);
                }
            }
            await LoadLookupsAsync();
            return View("Form", model);
        }

        [Authorize(Roles = RoleNames.HrAdmin)]
        [HttpGet]
        public async Task<IActionResult> Delete(int id)
        {
            var e = await _facade.GetCandidateByIdAsync(id);
            if (e == null) return NotFound();
            return View("~/Views/Shared/DeleteConfirm.cshtml",
                new DeleteViewModel { Id = id, Title = "Delete candidate", Message = e.FullName });
        }

        [Authorize(Roles = RoleNames.HrAdmin)]
        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteConfirmed(int id) =>
            TryAsync(async () =>
            {
                if (!await _facade.DeleteCandidateAsync(id)) throw new BusinessException("Record not found.");
            }, "Candidate deleted.");


        private async Task LoadLookupsAsync()
        {
            await Task.CompletedTask;
        }
    }
}
