using System.Reflection;
using HR.DataAccess.Interface;
using HR.Entities;
using HR.Facade.Interface;
using HR.Integration.Ai;

namespace HR.UnitTests
{
    // In-memory repository: rows live in a list, so business rules run without SQL Server.
    public class FakeRepository<T> : IRepository<T> where T : class
    {
        // Primary key: the [Key] property (e.g. JobApplication.ApplicationId), else <EntityName>Id.
        private static readonly PropertyInfo Key =
            typeof(T).GetProperties().FirstOrDefault(p => p.GetCustomAttribute<System.ComponentModel.DataAnnotations.KeyAttribute>() != null)
            ?? typeof(T).GetProperty(typeof(T).Name + "Id")!;
        private static readonly MethodInfo Clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance)!;
        public readonly List<T> Rows = new();
        private int _next = 1;

        protected static T Copy(T e) => (T)Clone.Invoke(e, null)!;
        protected static int IdOf(T e) => (int)Key.GetValue(e)!;
        private static bool IsDeleted(T e) => e is ISoftDelete s && s.IsDeleted;

        public virtual Task<List<T>> GetAllAsync() => Task.FromResult(Rows.Where(r => !IsDeleted(r)).Select(Copy).ToList());
        public virtual Task<T?> GetByIdAsync(int id) => Task.FromResult(Rows.Where(r => !IsDeleted(r) && IdOf(r) == id).Select(Copy).FirstOrDefault());
        public Task AddAsync(T entity) { Key.SetValue(entity, _next++); Rows.Add(Copy(entity)); return Task.CompletedTask; }
        public Task UpdateAsync(T entity) { Rows[Rows.FindIndex(r => IdOf(r) == IdOf(entity))] = Copy(entity); return Task.CompletedTask; }
        public Task<bool> DeleteAsync(int id) => Task.FromResult(Rows.RemoveAll(r => IdOf(r) == id) > 0);
    }

    public class FakeLeaveTypeRepo : FakeRepository<LeaveType>, ILeaveTypeRepository { }

    public class FakeUserRepo : FakeRepository<User>, IUserRepository
    {
        public Task<User?> GetByEmailAsync(string email) => Task.FromResult(Rows.FirstOrDefault(u => u.Email == email));
    }

    public class FakeEmployeeRepo : FakeRepository<Employee>, IEmployeeRepository
    {
        public Task<Employee?> GetByUserIdAsync(int userId) => Task.FromResult(Rows.FirstOrDefault(e => e.UserId == userId));
        public Task<List<Employee>> GetActiveAsync() => GetAllAsync();
        public Task<int> GetNextNumberAsync() => Task.FromResult(Rows.Count + 1);
    }

    // Like the real repository: returns the leave together with its employee, user and leave type.
    public class FakeLeaveRepo : FakeRepository<LeaveRequest>, ILeaveRequestRepository
    {
        private readonly FakeEmployeeRepo _employees;
        private readonly FakeUserRepo _users;
        private readonly FakeLeaveTypeRepo _types;

        public FakeLeaveRepo(FakeEmployeeRepo employees, FakeUserRepo users, FakeLeaveTypeRepo types)
        {
            _employees = employees; _users = users; _types = types;
        }

        public override async Task<LeaveRequest?> GetByIdAsync(int id)
        {
            var l = await base.GetByIdAsync(id);
            if (l == null) return null;
            var emp = _employees.Rows.First(e => e.EmployeeId == l.EmployeeId);
            emp.User = _users.Rows.First(u => u.UserId == emp.UserId);
            l.Employee = emp;
            l.LeaveType = _types.Rows.First(t => t.LeaveTypeId == l.LeaveTypeId);
            return l;
        }

        public Task<bool> HasOverlapAsync(int employeeId, DateTime from, DateTime to, int excludeId) =>
            Task.FromResult(Rows.Any(r => r.EmployeeId == employeeId && r.LeaveRequestId != excludeId
                && (r.Status == HR.Framework.LeaveStatus.Pending || r.Status == HR.Framework.LeaveStatus.Approved)
                && r.FromDate <= to && r.ToDate >= from));

        public Task<int> GetUsedDaysAsync(int employeeId, int leaveTypeId, int year, int excludeId) =>
            Task.FromResult(Rows.Where(r => r.EmployeeId == employeeId && r.LeaveTypeId == leaveTypeId && r.FromDate.Year == year
                && r.LeaveRequestId != excludeId && r.Status != HR.Framework.LeaveStatus.Rejected).Sum(r => r.TotalDays));
    }

    public class FakePayrollRepo : FakeRepository<Payroll>, IPayrollRepository
    {
        public Task<bool> ExistsAsync(int employeeId, int month, int year, int excludeId) =>
            Task.FromResult(Rows.Any(p => p.EmployeeId == employeeId && p.Month == month && p.Year == year && p.PayrollId != excludeId));
    }

    public class FakeApplicationRepo : FakeRepository<JobApplication>, IJobApplicationRepository
    {
        public Task<List<JobApplication>> GetByCandidateAsync(int candidateId) => Task.FromResult(Rows.Where(a => a.CandidateId == candidateId).ToList());
        public Task<bool> ExistsAsync(int jobOpeningId, int candidateId) => Task.FromResult(Rows.Any(a => a.JobOpeningId == jobOpeningId && a.CandidateId == candidateId));
    }

    public class FakeAiScreeningRepo : FakeRepository<AiScreening>, IAiScreeningRepository
    {
        public Task<AiScreening?> GetLatestAsync(int applicationId) => Task.FromResult(Rows.LastOrDefault(r => r.ApplicationId == applicationId));
        public Task<Dictionary<int, AiScreening>> GetLatestForAllAsync() =>
            Task.FromResult(Rows.GroupBy(r => r.ApplicationId).ToDictionary(g => g.Key, g => g.Last()));
    }

    // Records every notification instead of saving it.
    public class FakeNotifications : INotificationFacade
    {
        public readonly List<(int UserId, string Title, string Message)> Sent = new();
        public Task<List<Notification>> GetMineAsync(int userId, int take = 50) => Task.FromResult(new List<Notification>());
        public Task<int> CountUnreadAsync(int userId) => Task.FromResult(0);
        public Task<Notification?> OpenAsync(int id, int userId) => Task.FromResult<Notification?>(null);
        public Task MarkAllReadAsync(int userId) => Task.CompletedTask;
        public Task NotifyUserAsync(int userId, string title, string message, string? link = null)
        {
            Sent.Add((userId, title, message));
            return Task.CompletedTask;
        }
        public Task NotifyEmployeeAsync(int employeeId, string title, string message, string? link = null) => Task.CompletedTask;
    }

    // Fake AI: returns a prepared answer and remembers the prompt (no internet, no API key).
    public class FakeAiClient : IAiClient
    {
        public string Answer { get; set; } = "{}";
        public string? LastPrompt { get; private set; }
        public AiDocument? LastDocument { get; private set; }
        public bool IsEnabled => true;
        public string Model => "fake-model";

        public Task<string> CompleteAsync(string system, string prompt, AiDocument? document = null, CancellationToken cancellationToken = default)
        {
            LastPrompt = prompt;
            LastDocument = document;
            return Task.FromResult(Answer);
        }
    }
}
