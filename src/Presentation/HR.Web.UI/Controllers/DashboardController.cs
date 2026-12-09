using HR.DataAccess.Reporting;
using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using HR.Web.UI.Filters;
using HR.Web.UI.Helpers;
using HR.Web.UI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HR.Web.UI.Controllers
{
    [Authorize]
    public class DashboardController : AppController
    {
        private readonly IJobApplicationFacade _applicationFacade;
        private readonly IReportFacade _reports;
        private readonly IRecordFacade _records;
        private readonly IDemoDataFacade _demo;
        private readonly ILeaveRequestFacade _leaves;
        private readonly IAttendanceFacade _attendance;
        private readonly IEmployeeFacade _employees;
        private readonly IAuditLogFacade _audit;
        private readonly IWebHostEnvironment _env;
        private readonly IUserFacade _users;
        private readonly IHrAssistantFacade _copilot;
        private readonly IPayrollFacade _payroll;

        public DashboardController(IJobApplicationFacade applicationFacade, IReportFacade reports, IRecordFacade records, IDemoDataFacade demo,
            ILeaveRequestFacade leaves, IAttendanceFacade attendance, IEmployeeFacade employees, IAuditLogFacade audit, IWebHostEnvironment env, IUserFacade users, IHrAssistantFacade copilot, IPayrollFacade payroll)
        {
            _applicationFacade = applicationFacade;
            _reports = reports;
            _records = records;
            _demo = demo;
            _leaves = leaves;
            _attendance = attendance;
            _employees = employees;
            _audit = audit;
            _env = env;
            _users = users;
            _copilot = copilot;
            _payroll = payroll;
        }

        public async Task<IActionResult> Index([FromQuery] ReportFilter filter, bool apply = false, DateTime? date = null, int? dept = null, string? preview = null)
        {
            if (User.IsInRole(RoleNames.Candidate))
                return RedirectToAction("MyApplications", "Careers");

            var vm = new HrmsDashboardViewModel();
            ViewBag.CopilotOn = _copilot.IsEnabled;
            // Role switcher for demos: HR/Admin can preview what an employee sees.
            vm.PreviewAsEmployee = preview == "employee" && !User.IsInRole(RoleNames.Employee);
            if (User.IsInRole(RoleNames.Employee) || vm.PreviewAsEmployee)
                return View(vm); // employees see their self-service cards

            vm.Date = (date ?? DateTime.Today).Date;
            vm.DepartmentId = dept;

            var allEmployees = await _employees.GetEmployeesAsync();
            var employees = allEmployees.Where(e => e.Status != EmployeeStatus.Terminated).ToList();
            var leaves = await _leaves.GetLeaveRequestsAsync();

            // Demo mode: if nobody is marked for today yet, mark realistic attendance so the dashboard is not empty.
            if (_env.IsDevelopment() && vm.Date == DateTime.Today)
                await SeedTodayAttendanceAsync(employees, leaves);

            var attendance = await _attendance.GetAttendancesAsync();
            vm.Stats = await _reports.GetDashboardAsync();
            vm.Charts = await _reports.GetDashboardChartsAsync(vm.Date, dept);
            vm.OpenJobs = vm.Stats.OpenJobs;
            vm.TotalApplications = vm.Stats.Applications;

            // ---- KPI 2: attendance for the selected day ----
            var scoped = dept.HasValue ? employees.Where(e => e.DepartmentId == dept.Value).ToList() : employees;
            var ids = scoped.Select(e => e.EmployeeId).ToHashSet();
            var day = attendance.Where(a => a.Date.Date == vm.Date && ids.Contains(a.EmployeeId)).ToList();
            vm.CheckedIn = day.Count(a => a.Status == AttendanceStatus.Present || a.Status == AttendanceStatus.Late);
            vm.LateToday = day.Count(a => a.Status == AttendanceStatus.Late);
            vm.AttendancePercent = scoped.Count == 0 ? 0 : Math.Round(vm.CheckedIn * 100m / scoped.Count, 1);

            // ---- KPI 4: payroll estimate = basic + 10% allowance - 5% deduction (same rule as payroll generation) ----
            vm.PayrollBasic = scoped.Sum(e => e.Salary);
            vm.TotalEmployees = scoped.Count;
            vm.PendingLeaves = leaves.Count(l => l.Status == LeaveStatus.Pending && ids.Contains(l.EmployeeId));
            vm.PayrollEstimate = Math.Round(vm.PayrollBasic * 1.05m, 0);
            vm.PayrollAllowance = Math.Round(vm.PayrollBasic * PayrollRules.AllowancePercent / 100m, 0);
            vm.PayrollDeduction = Math.Round(vm.PayrollBasic * PayrollRules.DeductionPercent / 100m, 0);

            // ---- Processed payroll (real payslips generated for the selected month) ----
            var deptOf = allEmployees.ToDictionary(e => e.EmployeeId, e => e.DepartmentId);
            var processed = (await _payroll.GetPayrollsAsync())
                .Where(p => p.Month == vm.Date.Month && p.Year == vm.Date.Year
                         && (!dept.HasValue || (deptOf.TryGetValue(p.EmployeeId, out var pd) && pd == dept.Value)))
                .ToList();
            vm.ProcessedCount = processed.Count;
            vm.ProcessedPaid = processed.Count(p => p.Status == PayrollStatus.Paid);
            vm.ProcessedBasic = processed.Sum(p => p.BasicSalary);
            vm.ProcessedAllowance = processed.Sum(p => p.Allowance);
            vm.ProcessedDeduction = processed.Sum(p => p.Deduction);
            vm.ProcessedNet = processed.Sum(p => p.NetSalary);
            vm.ProcessedLastGenerated = processed.Count == 0 ? null : processed.Max(p => p.GeneratedAt);

            // ---- Department headcount + payroll cost by department ----
            var deptNames = await _records.GetLookupAsync(typeof(Department));
            var desigNames = await _records.GetLookupAsync(typeof(Designation));
            vm.AverageSalary = scoped.Count == 0 ? 0 : Math.Round(scoped.Average(e => e.Salary), 0);
            vm.RecentEmployees = scoped.OrderByDescending(e => e.JoinDate).Take(5)
                .Select(e => new DashboardEmployeeRow(e.EmployeeId, e.EmployeeCode, e.User?.FullName ?? e.EmployeeCode,
                    deptNames.TryGetValue(e.DepartmentId, out var dn2) ? dn2 : "", e.DesignationId is int dg && desigNames.TryGetValue(dg, out var gn) ? gn : "", e.Status))
                .ToList();
            vm.Departments = deptNames;
            if (dept.HasValue && deptNames.TryGetValue(dept.Value, out var dn)) vm.FilterLabel = dn;
            foreach (var g in employees.GroupBy(e => e.DepartmentId).OrderByDescending(g => g.Count()))
            {
                var name = deptNames.TryGetValue(g.Key, out var n) ? n : "Dept " + g.Key;
                vm.Headcount.Add((name, g.Count()));
                if (g.Key == dept) vm.SelectedDepartmentName = name;
                vm.PayrollByDepartment.Add((name, g.Sum(e => e.Salary) * 1.05m));
            }

            // ---- Trend: last 6 months attendance % and leave days ----
            // History uses every employee in scope, including people who have since been terminated,
            // otherwise their old attendance rows silently disappear from past months.
            var histIds = allEmployees.Where(e => !dept.HasValue || e.DepartmentId == dept.Value).Select(e => e.EmployeeId).ToHashSet();
            for (var i = 5; i >= 0; i--)
            {
                var m = new DateTime(vm.Date.Year, vm.Date.Month, 1).AddMonths(-i);
                var monthEndDay = m.AddMonths(1).AddDays(-1) < vm.Date ? m.AddMonths(1).AddDays(-1) : vm.Date; // never count days after the selected date
                var monthRows = attendance.Where(a => a.Date.Date >= m && a.Date.Date <= monthEndDay && histIds.Contains(a.EmployeeId)).ToList();
                var present = monthRows.Count(a => a.Status == AttendanceStatus.Present || a.Status == AttendanceStatus.Late);
                // -1 = no attendance recorded that month (the chart leaves a gap instead of dropping to 0%)
                vm.AttendanceTrend.Add((m.ToString("MMM"), monthRows.Count == 0 ? -1 : (int)Math.Round(present * 100.0 / monthRows.Count)));
                var monthEnd = m.AddMonths(1).AddDays(-1);
                var leaveDays = leaves.Where(l => l.Status == LeaveStatus.Approved && histIds.Contains(l.EmployeeId) && l.FromDate.Date <= monthEnd && l.ToDate.Date >= m)
                    .Sum(l => (Min(l.ToDate.Date, monthEnd) - Max(l.FromDate.Date, m)).Days + 1);
                vm.LeaveTrend.Add((m.ToString("MMM"), leaveDays));
            }

            // ---- Pending approvals (oldest first) ----
            vm.PendingApprovals = leaves.Where(l => l.Status == LeaveStatus.Pending && ids.Contains(l.EmployeeId)).OrderBy(l => l.FromDate).Take(6).ToList();

            // ---- Alerts ----
            var monthStart = vm.Date.AddDays(-30); // rolling month
            var frequent = attendance.Where(a => a.Status == AttendanceStatus.Absent && a.Date >= monthStart && a.Date <= vm.Date && ids.Contains(a.EmployeeId))
                .GroupBy(a => a.EmployeeId).Where(g => g.Count() > AttendanceRules.FrequentAbsenceLimit).ToList();
            foreach (var g in frequent)
            {
                var emp = employees.FirstOrDefault(e => e.EmployeeId == g.Key);
                if (emp != null)
                    vm.Alerts.Add(new DashboardAlert("danger", "alert-circle", $"{emp.User?.FullName ?? emp.EmployeeCode} was absent {g.Count()} days in the last 30 days", $"/Employees/Profile/{emp.EmployeeId}"));
            }
            if (vm.Stats.ContractsExpiring > 0) vm.Alerts.Add(new DashboardAlert("warning", "alert-triangle", $"{vm.Stats.ContractsExpiring} contract(s) expire within 30 days", "#contracts"));
            if (vm.Stats.PendingRequests > 0) vm.Alerts.Add(new DashboardAlert("info", "home", $"{vm.Stats.PendingRequests} work-from-home request(s) waiting", "/WorkFromHomeRequests"));
            if (vm.Stats.OpenRequisitions > 0) vm.Alerts.Add(new DashboardAlert("info", "file-text", $"{vm.Stats.OpenRequisitions} open manpower requisition(s) · {vm.Stats.OpenJobs} job(s) published", "/ManpowerRequisitions"));
            if (vm.Stats.RunningLoans > 0) vm.Alerts.Add(new DashboardAlert("neutral", "credit-card", $"{vm.Stats.RunningLoans} running loan(s) to deduct from payroll", "/LoanAdvances"));
            if (vm.Stats.RunningTrainings > 0) vm.Alerts.Add(new DashboardAlert("neutral", "graduation-cap", $"{vm.Stats.RunningTrainings} training programme(s) running", "/TrainingPrograms"));

            // ---- Smart insights (rule-based patterns found in the data) ----
            BuildInsights(vm, employees, attendance, ids);

            // ---- Recent system activity (audit log) ----
            var (logs, _) = await _audit.SearchAsync(null, 1, 40);
            vm.RecentActivity = logs.Where(l => l.EntityName != nameof(Notification) && l.EntityName != nameof(AuditLog))
                .OrderByDescending(l => l.CreatedAt).Take(7).ToList();

            var applications = await _applicationFacade.GetJobApplicationsAsync();
            vm.ApplicationsByStatus = ApplicationStatus.All.ToDictionary(s => s, s => applications.Count(a => a.Status == s));

            vm.Filter = filter;
            vm.Branches = await _records.GetLookupAsync(typeof(Branch));
            vm.Designations = await _records.GetLookupAsync(typeof(Designation));
            if (apply)
            {
                vm.Searched = true;
                vm.Results = await _reports.SearchEmployeesAsync(filter);
            }
            return View(vm);
        }

        // One-click approve / reject from the dashboard (called with fetch, returns JSON).
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.HrAdmin)]
        public async Task<IActionResult> QuickDecide(int id, bool approve, int? dept)
        {
            try
            {
                var me = await _employees.GetEmployeeByUserIdAsync(User.GetUserId());
                await _leaves.DecideAsync(id, approve, me?.EmployeeId); // saves + writes the audit log + emails the employee
                var all = await _leaves.GetLeaveRequestsAsync();
                var leave = all.First(l => l.LeaveRequestId == id);
                var today = DateTime.Today;
                return Json(new
                {
                    ok = true,
                    pending = all.Count(l => l.Status == LeaveStatus.Pending && (!dept.HasValue || l.Employee?.DepartmentId == dept)),
                    onLeaveToday = all.Count(l => l.Status == LeaveStatus.Approved && l.FromDate.Date <= today && l.ToDate.Date >= today),
                    message = $"{leave.Employee?.User?.FullName}'s leave {(approve ? "approved" : "rejected")}",
                    activity = new { user = User.Identity?.Name ?? "HR", text = $"{(approve ? "approved" : "rejected")} leave of {leave.Employee?.User?.FullName}", entity = "LeaveRequest #" + id }
                });
            }
            catch (BusinessException ex)
            {
                return Json(new { ok = false, message = ex.Message });
            }
        }

        // HR Copilot chatbot: question + last messages in, answer out (JSON). Anti-forgery token comes in the request header.
        public record CopilotRequest(string Question, List<ChatTurn>? History);

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.Staff)]
        public async Task<IActionResult> Ask([FromBody] CopilotRequest req)
        {
            // The Copilot only receives the parts of the database this user is allowed to open.
            var access = new CopilotAccess(
                Employees: HttpContext.Can("Employee.View"),
                Salaries: HttpContext.Can("Payroll.View"),
                Attendance: HttpContext.Can("Attendance.View"),
                Leave: HttpContext.Can("LeaveRequest.View"),
                Recruitment: HttpContext.Can("JobApplication.View"));
            try { return Json(new { ok = true, answer = await _copilot.AskAsync(req.Question, req.History ?? new(), access) }); }
            catch (BusinessException ex) { return Json(new { ok = false, answer = ex.Message }); }
            catch (Exception) { return Json(new { ok = false, answer = "Sorry, the assistant could not answer right now. Please try again." }); }
        }

        // Live search for the "Find employee" box (JSON, typed-as-you-go).
        [Authorize(Roles = RoleNames.Staff)]
        public async Task<IActionResult> SearchEmployees(string? q, int? dept)
        {
            var rows = await _reports.SearchEmployeesAsync(new ReportFilter { DepartmentId = dept });
            if (!string.IsNullOrWhiteSpace(q))
                rows = rows.Where(r => r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Code.Contains(q, StringComparison.OrdinalIgnoreCase)
                                    || r.Designation.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            return Json(rows.Take(12).Select(r => new { r.EmployeeId, r.Code, r.Name, r.Department, r.Designation, r.Status }));
        }

        // Attendance sheet for the selected day / department as CSV (opens in Excel).
        [Authorize(Roles = RoleNames.Staff)]
        public async Task<IActionResult> ExportAttendance(DateTime? date, int? dept)
        {
            var day = (date ?? DateTime.Today).Date;
            var employees = (await _employees.GetEmployeesAsync()).Where(e => e.Status != EmployeeStatus.Terminated && (!dept.HasValue || e.DepartmentId == dept)).ToList();
            var rows = (await _attendance.GetAttendancesAsync()).Where(a => a.Date.Date == day).ToDictionary(a => a.EmployeeId, a => a);
            var deptNames = await _records.GetLookupAsync(typeof(Department));
            var sb = new System.Text.StringBuilder("Date,Employee code,Employee,Department,Status,Check in,Check out\r\n");
            foreach (var e in employees.OrderBy(e => e.EmployeeCode))
            {
                rows.TryGetValue(e.EmployeeId, out var a);
                sb.Append($"{day:yyyy-MM-dd},{e.EmployeeCode},\"{e.User?.FullName}\",\"{(deptNames.TryGetValue(e.DepartmentId, out var d) ? d : "")}\",{a?.Status ?? "Not marked"},{a?.CheckIn:hh\\:mm},{a?.CheckOut:hh\\:mm}\r\n");
            }
            var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return File(bytes, "text/csv", $"attendance-{day:yyyy-MM-dd}.csv");
        }

        // Payroll sheet for a month as CSV: the generated payslips (Payroll table). Nothing is calculated here.
        [Authorize(Roles = RoleNames.HrAdmin)]
        public async Task<IActionResult> ExportPayroll(int month, int year, int? dept)
        {
            var employees = (await _employees.GetEmployeesAsync()).ToDictionary(e => e.EmployeeId);
            var deptNames = await _records.GetLookupAsync(typeof(Department));
            var rows = (await _payroll.GetPayrollsAsync())
                .Where(p => p.Month == month && p.Year == year && employees.ContainsKey(p.EmployeeId) && (!dept.HasValue || employees[p.EmployeeId].DepartmentId == dept))
                .OrderBy(p => employees[p.EmployeeId].EmployeeCode).ToList();
            var sb = new System.Text.StringBuilder("Month,Employee code,Employee,Department,Basic,Allowance,Deduction,Net,Status\r\n");
            foreach (var p in rows)
            {
                var e = employees[p.EmployeeId];
                sb.Append(System.FormattableString.Invariant($"{year}-{month:00},{e.EmployeeCode},\"{e.User?.FullName}\",\"{(deptNames.TryGetValue(e.DepartmentId, out var d) ? d : "")}\",{p.BasicSalary:0.00},{p.Allowance:0.00},{p.Deduction:0.00},{p.NetSalary:0.00},{p.Status}\r\n"));
            }
            if (rows.Count == 0) sb.Append($"No payslips generated for {year}-{month:00}.\r\n");
            var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return File(bytes, "text/csv", $"payroll-{year}-{month:00}.csv");
        }

        // HR/Admin: adds today's demo activity (attendance, leave requests, applications, insight patterns). Safe to run daily.
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.HrAdmin)]
        public async Task<IActionResult> LoadTodayDemo()
        {
            try { TempData["Success"] = await _demo.LoadTodayAsync(); }
            catch (BusinessException ex) { TempData["Error"] = ex.Message; }
            catch (Exception ex) { TempData["Error"] = "Today's demo data could not be added: " + (ex.InnerException?.Message ?? ex.Message); }
            return RedirectToAction(nameof(Index));
        }

        // Admin only: one new password for all employee accounts.
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.AdminOnly)]
        public async Task<IActionResult> ResetEmployeePasswords(string? newPassword, bool useEmail = false)
        {
            try
            {
                var n = await _users.ResetEmployeePasswordsAsync(newPassword, useEmail);
                TempData["Success"] = useEmail
                    ? $"Password changed for {n} employee account(s): each password is now the employee's own e-mail."
                    : $"Password changed for {n} employee account(s).";
            }
            catch (BusinessException ex) { TempData["Error"] = ex.Message; }
            return RedirectToAction(nameof(Index));
        }

        // Admin only: change the e-mail domain of all employees (e.g. demo.hr -> company.com).
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.AdminOnly)]
        public async Task<IActionResult> ChangeEmailDomain(string domain)
        {
            try { TempData["Success"] = $"E-mail changed for {await _users.ChangeEmployeeEmailDomainAsync(domain)} employee account(s) to @{domain?.Trim().TrimStart('@')}."; }
            catch (BusinessException ex) { TempData["Error"] = ex.Message; }
            return RedirectToAction(nameof(Index));
        }

        // Admin only: fills sample employees, attendance, leave, payroll, jobs... once.
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = RoleNames.AdminOnly)]
        public async Task<IActionResult> LoadDemoData()
        {
            try { TempData["Success"] = await _demo.LoadAsync(); }
            catch (BusinessException ex) { TempData["Error"] = ex.Message; }
            catch (Exception ex) { TempData["Error"] = "Demo data could not be loaded: " + (ex.InnerException?.Message ?? ex.Message); }
            return RedirectToAction(nameof(Index));
        }

        private async Task SeedTodayAttendanceAsync(List<Employee> employees, List<LeaveRequest> leaves)
        {
            var today = DateTime.Today;
            if (today.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday || employees.Count == 0) return; // weekend in Bangladesh
            if ((await _attendance.GetAttendancesAsync()).Any(a => a.Date.Date == today)) return;

            foreach (var e in employees)
            {
                var onLeave = leaves.Any(l => l.EmployeeId == e.EmployeeId && l.Status == LeaveStatus.Approved && l.FromDate.Date <= today && l.ToDate.Date >= today);
                var roll = (e.EmployeeId * 37 + today.DayOfYear * 11) % 100; // stable "random" per employee per day
                var row = new Attendance { EmployeeId = e.EmployeeId, Date = today };
                if (onLeave) row.Status = AttendanceStatus.OnLeave;
                else if (roll < 8) row.Status = AttendanceStatus.Absent;
                else if (roll < 20) { row.Status = AttendanceStatus.Late; row.CheckIn = new TimeSpan(9, 20 + roll % 30, 0); }
                else { row.Status = AttendanceStatus.Present; row.CheckIn = new TimeSpan(8, 30 + roll % 25, 0); }
                try { await _attendance.AddAttendanceAsync(row); } catch (BusinessException) { /* skip invalid rows */ }
            }
        }

        private static void BuildInsights(HrmsDashboardViewModel vm, List<Employee> employees, List<Attendance> attendance, HashSet<int> ids)
        {
            var total = vm.PayrollByDepartment.Sum(p => p.Value);
            if (total > 0)
            {
                var top = vm.PayrollByDepartment.OrderByDescending(p => p.Value).First();
                vm.Insights.Add(new DashboardInsight("wallet", $"{top.Label} has the highest payroll share ({top.Value * 100 / total:0.0}%)", "info"));
            }

            // consecutive absences: absent on two working days in a row within the last 30 days
            var since = vm.Date.AddDays(-30);
            var streaks = attendance.Where(a => ids.Contains(a.EmployeeId) && a.Date >= since && a.Date <= vm.Date)
                .GroupBy(a => a.EmployeeId)
                .Count(g =>
                {
                    var days = g.OrderBy(a => a.Date).ToList();
                    for (var i = 1; i < days.Count; i++)
                        if (days[i].Status == AttendanceStatus.Absent && days[i - 1].Status == AttendanceStatus.Absent) return true;
                    return false;
                });
            if (streaks > 0) vm.Insights.Add(new DashboardInsight("calendar", $"{streaks} employee(s) had consecutive absences in the last 30 days", "danger"));

            // late rule: every 3 lates this month = half-day salary cut
            var monthStart = new DateTime(vm.Date.Year, vm.Date.Month, 1);
            var lateCut = attendance.Where(a => ids.Contains(a.EmployeeId) && a.Date >= monthStart && a.Date <= vm.Date && a.Status == AttendanceStatus.Late)
                .GroupBy(a => a.EmployeeId).Count(g => g.Count() >= AttendanceRules.LatesPerHalfDayCut);
            vm.Insights.Add(new DashboardInsight("clock", lateCut > 0
                ? $"{lateCut} employee(s) reached {AttendanceRules.LatesPerHalfDayCut}+ lates this month → ½-day payroll cut"
                : $"No one has reached {AttendanceRules.LatesPerHalfDayCut} late check-ins this month", lateCut > 0 ? "warning" : "ok"));

            // attendance vs last month
            var valid = vm.AttendanceTrend.Where(t => t.Value >= 0).ToList();
            if (valid.Count >= 2)
            {
                var diff = valid[^1].Value - valid[^2].Value;
                vm.Insights.Add(new DashboardInsight(diff >= 0 ? "trending-up" : "trending-down",
                    $"Attendance {(diff >= 0 ? "up" : "down")} {Math.Abs(diff)} pts vs {valid[^2].Label} ({valid[^1].Value}%)", diff >= 0 ? "ok" : "warning"));
            }

            if (vm.Stats.ContractsExpiring > 0)
                vm.Insights.Add(new DashboardInsight("file-text", $"{vm.Stats.ContractsExpiring} contract(s) need renewal action within 30 days", "warning"));
        }

        private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
        private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
    }
}
