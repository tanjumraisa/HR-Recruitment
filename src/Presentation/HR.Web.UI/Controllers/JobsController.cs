using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using HR.Web.UI.Helpers;
using HR.Web.UI.Models;
using HR.Web.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HR.Web.UI.Controllers
{
    [Authorize(Roles = RoleNames.Staff)]
    public class JobsController : AppController
    {
        private readonly IJobOpeningFacade _facade;
        private readonly IDepartmentFacade _departmentFacade;
        private readonly IDesignationFacade _designationFacade;

        public JobsController(IJobOpeningFacade facade, IDepartmentFacade departmentFacade, IDesignationFacade designationFacade)
        {
            _facade = facade;
            _departmentFacade = departmentFacade;
            _designationFacade = designationFacade;
        }

        private JobBoardPublisher Board => ActivatorUtilities.CreateInstance<JobBoardPublisher>(HttpContext.RequestServices);

        public async Task<IActionResult> Index()
        {
            var items = await _facade.GetJobOpeningsAsync();
            ViewBag.Board = Board;
            return View(items);
        }

        [Authorize(Roles = RoleNames.Staff)]
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadLookupsAsync();
            return View("Form", new JobOpening { Deadline = DateTime.Today.AddDays(30) });
        }

        [Authorize(Roles = RoleNames.Staff)]
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(JobOpening model)
        {
            model.PostedById = User.GetUserId();
            if (ModelState.IsValid)
            {
                try
                {
                    await _facade.AddJobOpeningAsync(model);
                    TempData["Success"] = "Job opening created.";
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
            var model = await _facade.GetJobOpeningByIdAsync(id);
            if (model == null) return NotFound();
            await LoadLookupsAsync();
            return View("Form", model);
        }

        [Authorize(Roles = RoleNames.Staff)]
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(JobOpening model)
        {
            if (ModelState.IsValid)
            {
                try
                {
                    if (!await _facade.UpdateJobOpeningAsync(model)) return NotFound();
                    TempData["Success"] = "Job opening updated.";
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
            var e = await _facade.GetJobOpeningByIdAsync(id);
            if (e == null) return NotFound();
            return View("~/Views/Shared/DeleteConfirm.cshtml",
                new DeleteViewModel { Id = id, Title = "Delete job opening", Message = e.Title });
        }

        [Authorize(Roles = RoleNames.HrAdmin)]
        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteConfirmed(int id) =>
            TryAsync(async () =>
            {
                if (!await _facade.DeleteJobOpeningAsync(id)) throw new BusinessException("Record not found.");
            }, "Job opening deleted.");

        // Publishing / closing a job also refreshes the public job board page.
        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> SetStatus(int id, string status) =>
            TryAsync(async () =>
            {
                await _facade.SetStatusAsync(id, status);
                await Board.PublishAsync(await _facade.GetJobOpeningsAsync());
            }, $"Job status changed to {status}. Public job board updated - push it to GitHub to put it online.");

        // Writes docs/jobs/index.html (all open jobs) for GitHub Pages.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> PublishBoard()
        {
            var board = Board;
            var n = await board.PublishAsync(await _facade.GetJobOpeningsAsync());
            TempData["Success"] = $"Public job board updated with {n} open job(s) in {board.OutputFolder}. Now commit & push in Visual Studio (Git Changes) - GitHub Pages shows it at {board.PublicUrl} within a minute.";
            return RedirectToAction(nameof(Index));
        }

        // Adds about 12 realistic open jobs (IT, HR, Accounts, Sales, Admin) and refreshes the public board.
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.HrAdmin)]
        public async Task<IActionResult> AddSampleJobs([FromServices] IDemoDataFacade demo)
        {
            try
            {
                var msg = await demo.LoadDemoJobsAsync();
                await Board.PublishAsync(await _facade.GetJobOpeningsAsync());
                TempData["Success"] = msg + " The public job board file was updated too.";
            }
            catch (BusinessException ex) { TempData["Error"] = ex.Message; }
            return RedirectToAction(nameof(Index));
        }

        private const string DemoCandidatePassword = "candidate123";

        // Demo for the AI assistant: three applicants with tailored CVs (perfect / good / weak) for every open job.
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.HrAdmin)]
        public async Task<IActionResult> AddDemoApplicants([FromServices] IUserFacade users)
        {
            try
            {
                var gen = ActivatorUtilities.CreateInstance<DemoApplicantGenerator>(HttpContext.RequestServices);
                var (added, skipped, notes) = await gen.AddForOpenJobsAsync(await _facade.GetJobOpeningsAsync());
                var logins = await users.CreateCandidateLoginsAsync(DemoCandidatePassword);   // so you can log in as any of them
                TempData["Success"] = $"{added} demo applicant(s) added with CVs. {logins.Count} candidate login(s) created: e-mail as shown on the Candidates page, password {DemoCandidatePassword}. Open Recruitment → AI assistant → Screen all to rank them."
                    + (skipped > 0 ? $" {skipped} skipped (already added or not allowed)." : "")
                    + (notes.Count > 0 ? " " + string.Join(" | ", notes.Take(3)) : "");
            }
            catch (BusinessException ex) { TempData["Error"] = ex.Message; }
            return RedirectToAction(nameof(Index));
        }

        // Online apply (Google Apps Script) settings: URL + secret key, kept in App_Data (not in Git).
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.HrAdmin)]
        public async Task<IActionResult> SaveOnlineApply([FromServices] IWebHostEnvironment env, string? formEndpoint, string? formKey)
        {
            formEndpoint = formEndpoint?.Trim();
            if (!string.IsNullOrEmpty(formEndpoint) && !formEndpoint.StartsWith("https://script.google.com/", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "The URL must be a Google Apps Script web-app link (https://script.google.com/macros/s/.../exec).";
                return RedirectToAction(nameof(Index));
            }
            var s = JobBoardSettingsStore.Load(env);
            s.FormEndpoint = formEndpoint;
            if (!string.IsNullOrWhiteSpace(formKey)) s.FormKey = formKey.Trim();   // empty = keep the saved key
            JobBoardSettingsStore.Save(env, s);
            await Board.PublishAsync(await _facade.GetJobOpeningsAsync());
            TempData["Success"] = "Online apply settings saved and the job board was regenerated with an \"Apply now\" form. Commit & push to put it online.";
            return RedirectToAction(nameof(Index));
        }

        // Pull new applications from the online form into HRMS.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ImportOnline(string? returnUrl)
        {
            try
            {
                var r = await ActivatorUtilities.CreateInstance<OnlineApplicationImporter>(HttpContext.RequestServices).ImportAsync();
                TempData["Success"] = r.Imported == 0 && r.Skipped == 0
                    ? "No new online applications."
                    : $"{r.Imported} online application(s) imported." + (r.Skipped > 0 ? $" {r.Skipped} skipped: " + string.Join(" | ", r.Notes) : "");
            }
            catch (BusinessException ex) { TempData["Error"] = ex.Message; }
            return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Index));
        }

        // Preview the public page exactly as job seekers will see it.
        [HttpGet]
        public async Task<IActionResult> PreviewBoard()
        {
            var open = (await _facade.GetJobOpeningsAsync()).Where(j => j.Status == JobStatus.Open && j.Deadline.Date >= DateTime.Today).OrderBy(j => j.Deadline).ToList();
            return Content(Board.Build(open), "text/html; charset=utf-8");
        }

        private async Task LoadLookupsAsync()
        {
            ViewBag.Departments = (await _departmentFacade.GetDepartmentsAsync()).Select(x => new SelectListItem(x.Name, x.DepartmentId.ToString())).ToList();
            ViewBag.Designations = (await _designationFacade.GetDesignationsAsync()).Select(x => new SelectListItem(x.Title, x.DesignationId.ToString())).ToList();
            await Task.CompletedTask;
        }
    }
}
