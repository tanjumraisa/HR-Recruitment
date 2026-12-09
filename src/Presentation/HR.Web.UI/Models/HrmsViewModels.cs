using HR.DataAccess.Reporting;
using HR.Facade.Interface;
using HR.Web.UI.Helpers;

namespace HR.Web.UI.Models
{
    public class CrudIndexViewModel
    {
        public EntityMeta Meta { get; set; } = null!;
        public ModuleInfo? Module { get; set; }
        public List<object> Items { get; set; } = new();
        public Dictionary<string, Dictionary<int, string>> Lookups { get; set; } = new();
        public Dictionary<string, int> Filters { get; set; } = new();
        public string? Q { get; set; }
        public int Page { get; set; }
        public int TotalPages { get; set; }
        public int Total { get; set; }
    }

    public class CrudFormViewModel
    {
        public EntityMeta Meta { get; set; } = null!;
        public ModuleInfo? Module { get; set; }
        public object Entity { get; set; } = null!;
        public bool IsNew { get; set; }
        public Dictionary<string, Dictionary<int, string>> Lookups { get; set; } = new();
        public string? ReturnUrl { get; set; }
    }

    public class ReportViewModel
    {
        public ReportInfo Info { get; set; } = null!;
        public ReportResult Result { get; set; } = null!;
        public ReportFilter Filter { get; set; } = new();
        public Dictionary<int, string> Branches { get; set; } = new();
        public Dictionary<int, string> Departments { get; set; } = new();
        public Dictionary<int, string> Designations { get; set; } = new();
    }

    public class HrmsDashboardViewModel : DashboardViewModel
    {
        public DashboardStats Stats { get; set; } = new();
        public DashboardCharts Charts { get; set; } = new();
        public DateTime Date { get; set; } = DateTime.Today;
        public int? DepartmentId { get; set; }
        public ReportFilter Filter { get; set; } = new();
        public bool Searched { get; set; }
        public List<EmployeeSearchRow> Results { get; set; } = new();
        public Dictionary<int, string> Branches { get; set; } = new();
        public Dictionary<int, string> Departments { get; set; } = new();
        public Dictionary<int, string> Designations { get; set; } = new();

        // Clean dashboard (4 KPIs -> 2 charts -> action widgets)
        public int CheckedIn { get; set; }
        public int LateToday { get; set; }
        public decimal AttendancePercent { get; set; }
        public decimal PayrollBasic { get; set; }
        public decimal PayrollEstimate { get; set; }
        public decimal PayrollAllowance { get; set; }
        public decimal PayrollDeduction { get; set; }
        // Payslips actually generated for the selected month (Payroll table)
        public int ProcessedCount { get; set; }
        public int ProcessedPaid { get; set; }
        public decimal ProcessedBasic { get; set; }
        public decimal ProcessedAllowance { get; set; }
        public decimal ProcessedDeduction { get; set; }
        public decimal ProcessedNet { get; set; }
        public DateTime? ProcessedLastGenerated { get; set; }
        public List<(string Label, int Value)> Headcount { get; set; } = new();
        public List<(string Label, decimal Value)> PayrollByDepartment { get; set; } = new();
        public List<(string Label, int Value)> AttendanceTrend { get; set; } = new();
        public List<(string Label, int Value)> LeaveTrend { get; set; } = new();
        public List<HR.Entities.LeaveRequest> PendingApprovals { get; set; } = new();
        public List<DashboardAlert> Alerts { get; set; } = new();
        public List<HR.Entities.AuditLog> RecentActivity { get; set; } = new();
        public List<DashboardInsight> Insights { get; set; } = new();
        public string? FilterLabel { get; set; }
        public string? SelectedDepartmentName { get; set; }
        public bool PreviewAsEmployee { get; set; }
        public List<DashboardEmployeeRow> RecentEmployees { get; set; } = new();
        public decimal AverageSalary { get; set; }
    }

    public record DashboardEmployeeRow(int Id, string Code, string Name, string Department, string Designation, string Status);

    public record DashboardInsight(string Icon, string Text, string Tone);

    // Tone: danger | warning | info | neutral. Icon is an HTML entity.
    public record DashboardAlert(string Tone, string Icon, string Text, string Link);
}
