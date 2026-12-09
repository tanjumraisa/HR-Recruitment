using System.Globalization;
using System.Text;
using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using HR.Integration.Ai;

namespace HR.Facade.Implementation
{
    // HR Copilot (chatbot on the dashboard).
    //  1. Builds a short, text "snapshot" of today's HR data from the facades (no direct SQL, same rules as the app).
    //  2. Sends snapshot + recent chat + question to the AI with strict instructions: answer ONLY from the data.
    //  3. Returns the answer (plain text with simple **bold** and "- " bullets) to the dashboard widget.
    // The AI only reads and explains; it never changes data (approvals stay with HR).
    public class HrAssistantFacade : IHrAssistantFacade
    {
        private readonly IAiClient _ai;
        private readonly IEmployeeFacade _employees;
        private readonly IAttendanceFacade _attendance;
        private readonly ILeaveRequestFacade _leaves;
        private readonly ILeaveTypeFacade _leaveTypes;
        private readonly IJobApplicationFacade _applications;
        private readonly IReportFacade _reports;
        private readonly IRecordFacade _records;
        private readonly IPayrollFacade _payroll;

        public HrAssistantFacade(IAiClient ai, IEmployeeFacade employees, IAttendanceFacade attendance, ILeaveRequestFacade leaves,
            ILeaveTypeFacade leaveTypes, IJobApplicationFacade applications, IReportFacade reports, IRecordFacade records, IPayrollFacade payroll)
        {
            _ai = ai;
            _employees = employees;
            _attendance = attendance;
            _leaves = leaves;
            _leaveTypes = leaveTypes;
            _applications = applications;
            _reports = reports;
            _records = records;
            _payroll = payroll;
        }

        public bool IsEnabled => _ai.IsEnabled;

        private const string SystemPrompt =
            "You are \"HR Copilot\", the assistant inside an HR & Recruitment Management System used by the HR team of a company in Bangladesh. " +
            "You receive a DATA SNAPSHOT generated from the live database, then the conversation. Rules: " +
            "1) Answer ONLY from the snapshot. If something is not in it, say you do not have that data and suggest the page to check. " +
            "2) Never invent names, numbers or dates. Do the arithmetic carefully. " +
            "3) Be short and practical: max about 8 lines, use '- ' bullets for lists and **bold** for key numbers or names. " +
            "4) When useful, end with one suggested next action and the page path, e.g. (open /Leaves). " +
            "5) You can draft polite e-mails or notices when asked; keep them short and professional. " +
            "6) Reply in the same language as the question (English or Bangla). " +
            "7) You cannot approve, reject or change anything yourself; tell the user which button to use. " +
            "8) Respect the [Access] line: if the user asks about data listed as NOT allowed, say they do not have permission to view it and should ask HR/Admin. Never guess that data.";

        public async Task<string> AskAsync(string question, IReadOnlyList<ChatTurn> history, CopilotAccess? access = null)
        {
            question = (question ?? string.Empty).Trim();
            if (question.Length == 0) throw new BusinessException("Please type a question.");
            if (question.Length > 1000) question = question[..1000];
            if (!_ai.IsEnabled) throw new BusinessException("AI is switched off. Turn it on in Software Settings → AI settings (free Gemini key).");

            var prompt = new StringBuilder();
            prompt.AppendLine("=== DATA SNAPSHOT ===");
            prompt.AppendLine(await BuildSnapshotAsync(access ?? CopilotAccess.Full));
            prompt.AppendLine("=== CONVERSATION ===");
            foreach (var t in history.TakeLast(6))
                prompt.AppendLine((t.Role == "assistant" ? "Copilot: " : "HR: ") + Cut(t.Text, 600));
            prompt.AppendLine("HR: " + question);
            prompt.AppendLine("Copilot:");

            try
            {
                var answer = (await _ai.CompleteAsync(SystemPrompt, prompt.ToString())).Trim();
                return answer.StartsWith("Copilot:") ? answer[8..].Trim() : answer;
            }
            catch (AiException ex)
            {
                throw new BusinessException(ex.Message);
            }
        }

        // ---------- the snapshot (kept compact to save tokens) ----------
        private async Task<string> BuildSnapshotAsync(CopilotAccess access)
        {
            var inv = CultureInfo.InvariantCulture;
            var today = DateTime.Today;
            var monthStart = new DateTime(today.Year, today.Month, 1);
            var sb = new StringBuilder();

            var depts = await _records.GetLookupAsync(typeof(Department));
            string Dept(int id) => depts.TryGetValue(id, out var n) ? n : "Dept " + id;
            var emps = (await _employees.GetEmployeesAsync()).Where(e => e.Status != EmployeeStatus.Terminated).ToList();
            string Name(int id) { var e = emps.FirstOrDefault(x => x.EmployeeId == id); return e == null ? "Employee #" + id : $"{e.User?.FullName} ({e.EmployeeCode})"; }
            var empIds = emps.Select(e => e.EmployeeId).ToHashSet();

            sb.AppendLine($"Today: {today:dddd, dd MMM yyyy}. Weekend: Friday and Saturday. Currency: Taka (BDT).");
            sb.AppendLine($"Rules: office starts {AttendanceRules.OfficeStart:hh\\:mm}, late after {AttendanceRules.OfficeStart.Add(AttendanceRules.GracePeriod):hh\\:mm}. " +
                          $"Payroll net = basic + {PayrollRules.AllowancePercent}% allowance - {PayrollRules.DeductionPercent}% statutory - unpaid absent days x (basic/{PayrollRules.WorkingDaysPerMonth}) - half day per {AttendanceRules.LatesPerHalfDayCut} lates. " +
                          $"Frequent absence alert: more than {AttendanceRules.FrequentAbsenceLimit} absences in 30 days.");

            var hidden = new List<string>();
            if (!access.Employees) hidden.Add("employee directory");
            if (!access.Salaries) hidden.Add("salaries and payroll");
            if (!access.Attendance) hidden.Add("attendance");
            if (!access.Leave) hidden.Add("leave");
            if (!access.Recruitment) hidden.Add("recruitment");
            sb.AppendLine("[Access] " + (hidden.Count == 0 ? "full HR access." : "this user is NOT allowed to see: " + string.Join(", ", hidden) + "."));

            // Employees & departments (salary figures only for users who may see payroll)
            sb.AppendLine($"\n[Employees] {emps.Count} active.");
            foreach (var g in emps.GroupBy(e => e.DepartmentId).OrderByDescending(g => g.Count()))
                sb.AppendLine(access.Salaries
                    ? $"- {Dept(g.Key)}: {g.Count()} people, basic salary total {g.Sum(e => e.Salary).ToString("#,0", inv)}, est. net payroll {(g.Sum(e => e.Salary) * 1.05m).ToString("#,0", inv)}"
                    : $"- {Dept(g.Key)}: {g.Count()} people");
            if (access.Salaries)
                sb.AppendLine($"Company monthly basic {emps.Sum(e => e.Salary).ToString("#,0", inv)}, estimated net payroll {(emps.Sum(e => e.Salary) * 1.05m).ToString("#,0", inv)}.");
            if (access.Employees)
                sb.AppendLine((access.Salaries ? "Directory (code | name | department | salary): " : "Directory (code | name | department): ") + string.Join("; ",
                    emps.OrderBy(e => e.EmployeeCode).Select(e => $"{e.EmployeeCode} | {e.User?.FullName} | {Dept(e.DepartmentId)}" + (access.Salaries ? $" | {e.Salary.ToString("#,0", inv)}" : ""))));

            // Processed payroll (payslips actually generated in the Payroll table)
            if (access.Salaries)
            {
                var payrolls = await _payroll.GetPayrollsAsync();
                for (var i = 2; i >= 0; i--)
                {
                    var m = monthStart.AddMonths(-i);
                    var rows = payrolls.Where(p => p.Month == m.Month && p.Year == m.Year && empIds.Contains(p.EmployeeId)).ToList();
                    sb.AppendLine(rows.Count == 0
                        ? $"[Payroll {m:MMM yyyy}] not processed yet (no payslips generated)."
                        : $"[Payroll {m:MMM yyyy}] {rows.Count} payslips, {rows.Count(p => p.Status == PayrollStatus.Paid)} paid; basic {rows.Sum(p => p.BasicSalary).ToString("#,0", inv)}, allowance {rows.Sum(p => p.Allowance).ToString("#,0", inv)}, deduction {rows.Sum(p => p.Deduction).ToString("#,0", inv)}, net {rows.Sum(p => p.NetSalary).ToString("#,0", inv)}.");
                }
            }

            if (access.Attendance)
            {
                // Attendance
                var att = (await _attendance.GetAttendancesAsync()).Where(a => empIds.Contains(a.EmployeeId) && a.Date >= today.AddDays(-35)).ToList();
                var todayRows = att.Where(a => a.Date.Date == today).ToList();
                string Names(IEnumerable<Attendance> rows) => rows.Any() ? string.Join(", ", rows.Select(r => Name(r.EmployeeId))) : "none";
                sb.AppendLine($"\n[Attendance today] marked {todayRows.Count} of {emps.Count}.");
                sb.AppendLine($"- Present on time ({todayRows.Count(a => a.Status == AttendanceStatus.Present)}).");
                sb.AppendLine($"- Late: {Names(todayRows.Where(a => a.Status == AttendanceStatus.Late))}");
                sb.AppendLine($"- Absent: {Names(todayRows.Where(a => a.Status == AttendanceStatus.Absent))}");
                sb.AppendLine($"- On leave: {Names(todayRows.Where(a => a.Status == AttendanceStatus.OnLeave))}");
                var notMarked = emps.Where(e => todayRows.All(a => a.EmployeeId != e.EmployeeId)).Select(e => $"{e.User?.FullName} ({e.EmployeeCode})").ToList();
                sb.AppendLine($"- Not marked yet: {(notMarked.Any() ? string.Join(", ", notMarked) : "none")}");

                var last30 = att.Where(a => a.Date >= today.AddDays(-30)).ToList();
                sb.AppendLine("[Last 30 days, per employee with issues] " + string.Join("; ", last30.GroupBy(a => a.EmployeeId)
                    .Select(g => new { g.Key, Abs = g.Count(a => a.Status == AttendanceStatus.Absent), Late = g.Count(a => a.Status == AttendanceStatus.Late && a.Date >= monthStart) })
                    .Where(x => x.Abs > 0 || x.Late > 0).OrderByDescending(x => x.Abs).ThenByDescending(x => x.Late)
                    .Select(x => $"{Name(x.Key)}: {x.Abs} absent, {x.Late} late this month")));
                for (var i = 5; i >= 0; i--)
                {
                    var m = monthStart.AddMonths(-i);
                    var rows = att.Where(a => a.Date.Year == m.Year && a.Date.Month == m.Month).ToList();
                    if (rows.Count > 0)
                        sb.AppendLine($"Attendance {m:MMM yyyy}: {Math.Round(rows.Count(a => a.Status is AttendanceStatus.Present or AttendanceStatus.Late) * 100.0 / rows.Count)}% present");
                }
            }

            if (access.Leave)
            {
                // Leave
                var types = await _leaveTypes.GetLeaveTypesAsync();
                sb.AppendLine("\n[Leave policy] " + string.Join(", ", types.Select(t => $"{t.Name} {t.DaysPerYear} days/year")));
                var leaves = (await _leaves.GetLeaveRequestsAsync()).Where(l => empIds.Contains(l.EmployeeId)).ToList();
                var pending = leaves.Where(l => l.Status == LeaveStatus.Pending).OrderBy(l => l.FromDate).ToList();
                sb.AppendLine($"[Pending leave requests] {pending.Count}");
                foreach (var l in pending.Take(15))
                    sb.AppendLine($"- #{l.LeaveRequestId} {Name(l.EmployeeId)} ({Dept(emps.First(e => e.EmployeeId == l.EmployeeId).DepartmentId)}): {l.LeaveType?.Name}, {l.FromDate:dd MMM}-{l.ToDate:dd MMM}, {l.TotalDays} days, reason: {Cut(l.Reason, 60)}");
                var upcoming = leaves.Where(l => l.Status == LeaveStatus.Approved && l.ToDate >= today && l.FromDate <= today.AddDays(14)).OrderBy(l => l.FromDate).ToList();
                sb.AppendLine("[Approved leave, today to next 14 days] " + (upcoming.Any() ? string.Join("; ", upcoming.Select(l => $"{Name(l.EmployeeId)} {l.LeaveType?.Name} {l.FromDate:dd MMM}-{l.ToDate:dd MMM}")) : "none"));
                sb.AppendLine("[Leave used this year per employee, approved+pending days] " + string.Join("; ", leaves
                    .Where(l => l.FromDate.Year == today.Year && (l.Status == LeaveStatus.Approved || l.Status == LeaveStatus.Pending))
                    .GroupBy(l => l.EmployeeId).OrderByDescending(g => g.Sum(l => l.TotalDays)).Take(12)
                    .Select(g => $"{Name(g.Key)} {g.Sum(l => l.TotalDays)}")));
            }

            if (access.Recruitment)
            {
                // Recruitment
                var apps = await _applications.GetJobApplicationsAsync();
                sb.AppendLine("\n[Recruitment pipeline] " + string.Join(", ", ApplicationStatus.All.Select(s => $"{s} {apps.Count(a => a.Status == s)}")));
                foreach (var j in apps.GroupBy(a => a.JobOpening?.Title ?? "Job").Take(8))
                    sb.AppendLine($"- {j.Key}: {j.Count()} applications ({string.Join(", ", j.GroupBy(a => a.Status).Select(s => $"{s.Key} {s.Count()}"))}); " +
                                  $"candidates: {string.Join(", ", j.Take(8).Select(a => $"{a.Candidate?.FullName} [{a.Status}]"))}");
                var newToday = apps.Where(a => a.AppliedAt.Date == today).ToList();
                sb.AppendLine($"Applications received today: {newToday.Count}" + (newToday.Any() ? " - " + string.Join(", ", newToday.Select(a => a.Candidate?.FullName)) : ""));
            }

            // Alerts
            var stats = await _reports.GetDashboardAsync();
            sb.AppendLine($"\n[Alerts] contracts expiring in 30 days: {stats.ContractsExpiring}" +
                          (stats.ExpiringContracts.Any() ? " (" + string.Join(", ", stats.ExpiringContracts.Select(c => $"{c.Name} {c.EndDate:dd MMM}")) + ")" : "") +
                          $"; pending other requests (WFH/overtime/corrections): {stats.PendingRequests}; open requisitions: {stats.OpenRequisitions}; running loans: {stats.RunningLoans}; open jobs: {stats.OpenJobs}.");
            sb.AppendLine("Upcoming holidays: " + (stats.UpcomingHolidays.Any() ? string.Join(", ", stats.UpcomingHolidays.Select(h => $"{h.Name} {h.Date:dd MMM}")) : "none"));
            sb.AppendLine("App pages: /Dashboard, /Employees, /Attendance, /Leaves, /Payroll, /Applications, /Jobs, /Reports, /AuditLogs");
            return sb.ToString();
        }

        private static string Cut(string? s, int max) => string.IsNullOrEmpty(s) ? "" : s.Length > max ? s[..max] + "…" : s;
    }
}
