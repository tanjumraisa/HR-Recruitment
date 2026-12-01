using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using HR.Web.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HR.Web.UI.Controllers
{
    public class JobDescriptionRequest
    {
        public string? Title { get; set; }
        public string? Department { get; set; }
        public string? EmploymentType { get; set; }
        public string? Notes { get; set; }
    }

    // AI Recruitment Assistant pages:
    //  /Ai             ranking of applications by AI match score (per job), "screen all" button
    //  /Ai/JobDescription  (AJAX) writes a job description for the job opening form
    [Authorize(Roles = RoleNames.Staff)]
    public class AiController : AppController
    {
        private readonly IAiRecruitmentFacade _ai;
        private readonly IJobApplicationFacade _applications;
        private readonly IJobOpeningFacade _jobs;
        private readonly IWebHostEnvironment _env;

        public AiController(IAiRecruitmentFacade ai, IJobApplicationFacade applications, IJobOpeningFacade jobs, IWebHostEnvironment env)
        {
            _ai = ai;
            _applications = applications;
            _jobs = jobs;
            _env = env;
        }

        public async Task<IActionResult> Index(int? jobId)
        {
            var apps = await _applications.GetJobApplicationsAsync();
            if (jobId > 0) apps = apps.Where(a => a.JobOpeningId == jobId).ToList();
            var scores = await _ai.GetLatestForAllAsync();

            ViewBag.Jobs = (await _jobs.GetJobOpeningsAsync()).OrderBy(j => j.Title).ToList();
            ViewBag.JobId = jobId;
            ViewBag.Scores = scores;
            ViewBag.Enabled = _ai.IsEnabled;
            return View(apps
                .OrderByDescending(a => scores.TryGetValue(a.ApplicationId, out var s) ? s.MatchScore : -1)
                .ThenByDescending(a => a.AppliedAt)
                .ToList());
        }

        // Screens up to 10 applications that have no AI result yet (each call takes a few seconds).
        // again = true screens them again (e.g. after CVs were added).
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ScreenAll(int? jobId, bool again = false)
        {
            var scores = await _ai.GetLatestForAllAsync();
            var todo = (await _applications.GetJobApplicationsAsync())
                .Where(a => (jobId is null or 0 || a.JobOpeningId == jobId) && (again || !scores.ContainsKey(a.ApplicationId))
                            && a.Status != ApplicationStatus.Rejected)
                .Take(10).ToList();

            var done = 0;
            try
            {
                foreach (var a in todo)
                {
                    var (cv, name) = await ResumeReader.LoadAsync(_env, a.Candidate);
                    await _ai.ScreenAsync(a.ApplicationId, cv, name);
                    done++;
                }
                TempData["Success"] = todo.Count == 0 ? "Every application is already screened. Use \"Screen again\" to refresh the scores." : $"AI screened {done} application(s).";
            }
            catch (BusinessException ex)
            {
                TempData["Error"] = $"Screened {done} application(s), then stopped: {ex.Message}";
            }
            return RedirectToAction(nameof(Index), new { jobId });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> JobDescription([FromForm] JobDescriptionRequest request)
        {
            try
            {
                var result = await _ai.WriteJobDescriptionAsync(request.Title ?? "", request.Department, request.EmploymentType, request.Notes);
                return Json(new { ok = true, description = result.Description, requirements = result.Requirements });
            }
            catch (BusinessException ex)
            {
                return Json(new { ok = false, error = ex.Message });
            }
        }
    }
}
