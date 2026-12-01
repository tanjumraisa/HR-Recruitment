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
    [Authorize(Roles = RoleNames.HrAdminEmployee)]
    public class PayrollController : AppController
    {
        private readonly IPayrollFacade _facade;
        private readonly IEmployeeFacade _employeeFacade;
        private readonly IAttendanceFacade _attendance;

        public PayrollController(IPayrollFacade facade, IEmployeeFacade employeeFacade, IAttendanceFacade attendance)
        {
            _facade = facade;
            _employeeFacade = employeeFacade;
            _attendance = attendance;
        }

        // Printable payslip (Ctrl+P / "Save as PDF"). Employees can open only their own.
        public async Task<IActionResult> Payslip(int id)
        {
            var p = (await _facade.GetPayrollsAsync()).FirstOrDefault(x => x.PayrollId == id);
            if (p == null) return NotFound();
            if (User.IsInRole(RoleNames.Employee))
            {
                var me = await _employeeFacade.GetEmployeeByUserIdAsync(User.GetUserId());
                if (me == null || me.EmployeeId != p.EmployeeId) return Forbid();
            }
            var rows = (await _attendance.GetAttendancesAsync())
                .Where(a => a.EmployeeId == p.EmployeeId && a.Date.Month == p.Month && a.Date.Year == p.Year).ToList();
            ViewBag.Breakdown = PayrollCalculator.Calculate(p.BasicSalary,
                rows.Count(a => a.Status == AttendanceStatus.Absent), rows.Count(a => a.Status == AttendanceStatus.Late));
            ViewBag.Present = rows.Count(a => a.Status == AttendanceStatus.Present || a.Status == AttendanceStatus.Late);
            ViewBag.OnLeave = rows.Count(a => a.Status == AttendanceStatus.OnLeave);
            return View(p);
        }

        // Download the payroll register as CSV (opens in Excel).
        [Authorize(Roles = RoleNames.HrAdmin)]
        public async Task<IActionResult> ExportCsv(int? month, int? year)
        {
            var items = (await _facade.GetPayrollsAsync())
                .Where(x => (!month.HasValue || x.Month == month) && (!year.HasValue || x.Year == year)).ToList();
            var sb = new System.Text.StringBuilder("Employee code,Employee,Month,Year,Basic,Allowance,Deduction,Net,Status\r\n");
            foreach (var x in items)
                sb.Append($"{Csv(x.Employee?.EmployeeCode)},{Csv(x.Employee?.User?.FullName)},{x.Month},{x.Year},{x.BasicSalary:0.00},{x.Allowance:0.00},{x.Deduction:0.00},{x.NetSalary:0.00},{x.Status}\r\n");
            var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return File(bytes, "text/csv", $"payroll-{(month.HasValue ? $"{year}-{month:00}" : "all")}.csv");
        }

        private static string Csv(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";

        public async Task<IActionResult> Index()
        {
            var items = await _facade.GetPayrollsAsync();
            if (User.IsInRole(RoleNames.Employee))
            {
                var me = await _employeeFacade.GetEmployeeByUserIdAsync(User.GetUserId());
                items = items.Where(x => me != null && x.EmployeeId == me.EmployeeId).ToList();
            }
            return View(items);
        }

        [Authorize(Roles = RoleNames.HrAdmin)]
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadLookupsAsync();
            return View("Form", new Payroll { Month = DateTime.Today.Month, Year = DateTime.Today.Year });
        }

        [Authorize(Roles = RoleNames.HrAdmin)]
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Payroll model)
        {
            if (ModelState.IsValid)
            {
                try
                {
                    await _facade.AddPayrollAsync(model);
                    TempData["Success"] = "Payroll record created.";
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
        public async Task<IActionResult> Edit(int id)
        {
            var model = await _facade.GetPayrollByIdAsync(id);
            if (model == null) return NotFound();
            await LoadLookupsAsync();
            return View("Form", model);
        }

        [Authorize(Roles = RoleNames.HrAdmin)]
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(Payroll model)
        {
            if (ModelState.IsValid)
            {
                try
                {
                    if (!await _facade.UpdatePayrollAsync(model)) return NotFound();
                    TempData["Success"] = "Payroll record updated.";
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
            var e = await _facade.GetPayrollByIdAsync(id);
            if (e == null) return NotFound();
            return View("~/Views/Shared/DeleteConfirm.cshtml",
                new DeleteViewModel { Id = id, Title = "Delete payroll record", Message = e.Employee.User.FullName + " " + e.Month + "/" + e.Year });
        }

        [Authorize(Roles = RoleNames.HrAdmin)]
        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteConfirmed(int id) =>
            TryAsync(async () =>
            {
                if (!await _facade.DeletePayrollAsync(id)) throw new BusinessException("Record not found.");
            }, "Payroll record deleted.");

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.HrAdmin)]
        public async Task<IActionResult> GenerateAll(int month, int year)
        {
            try
            {
                var count = await _facade.GenerateForAllAsync(month, year);
                TempData["Success"] = $"{count} payroll record(s) generated for {month}/{year}.";
            }
            catch (BusinessException ex)
            {
                TempData["Error"] = ex.Message;
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.HrAdmin)]
        public Task<IActionResult> MarkPaid(int id) =>
            TryAsync(() => _facade.MarkPaidAsync(id), "Payroll marked as paid.");

        private async Task LoadLookupsAsync()
        {
            ViewBag.Employees = (await _employeeFacade.GetEmployeesAsync()).Select(x => new SelectListItem(x.EmployeeCode + " - " + x.User.FullName, x.EmployeeId.ToString())).ToList();
            await Task.CompletedTask;
        }
    }
}
