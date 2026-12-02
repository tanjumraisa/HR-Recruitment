using HR.DataAccess.Interface;
using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using Microsoft.EntityFrameworkCore;


namespace HR.Facade.Implementation
{
    public class LeaveRequestFacade : ILeaveRequestFacade
    {
        private readonly ILeaveRequestRepository _repo;
        private readonly ILeaveTypeRepository _typeRepo;
        private readonly INotificationFacade _notifications;
        private readonly IUserRepository _users;

        public LeaveRequestFacade(ILeaveRequestRepository repo, ILeaveTypeRepository typeRepo, INotificationFacade notifications, IUserRepository users)
        {
            _repo = repo;
            _typeRepo = typeRepo;
            _notifications = notifications;
            _users = users;
        }

        public async Task<List<LeaveRequest>> GetLeaveRequestsAsync()
        {
            return await _repo.GetAllAsync();
        }

        public async Task<LeaveRequest?> GetLeaveRequestByIdAsync(int id)
        {
            return await _repo.GetByIdAsync(id);
        }

        public async Task AddLeaveRequestAsync(LeaveRequest entity)
        {
            ArgumentNullException.ThrowIfNull(entity);
            var e = entity;
            await ValidateAsync(e, null);
            e.Status = LeaveStatus.Pending; e.ApprovedById = null; e.AppliedAt = DateTime.UtcNow;
            await _repo.AddAsync(e);
            await NotifyApproversAsync(e.LeaveRequestId);
        }

        public async Task<bool> UpdateLeaveRequestAsync(LeaveRequest entity)
        {
            ArgumentNullException.ThrowIfNull(entity);
            var e = entity;
            var existing = await _repo.GetByIdAsync(e.LeaveRequestId);
            if (existing == null) return false;

            await ValidateAsync(e, existing);
            e.AppliedAt = existing.AppliedAt; e.ApprovedById = existing.ApprovedById;
            await _repo.UpdateAsync(e);
            return true;
        }

        public async Task<bool> DeleteLeaveRequestAsync(int id)
        {
            var existing = await _repo.GetByIdAsync(id);
            if (existing == null) return false;

            try
            {
                return await _repo.DeleteAsync(id);
            }
            catch (DbUpdateException)
            {
                throw new BusinessException("This record is used by other data and cannot be deleted.");
            }
        }

        private async Task ValidateAsync(LeaveRequest e, LeaveRequest? existing)
        {
            var type = await _typeRepo.GetByIdAsync(e.LeaveTypeId) ?? throw new BusinessException("Leave type not found.");
            if (e.ToDate.Date < e.FromDate.Date) throw new BusinessException("End date cannot be before start date.");
            if (existing == null && e.FromDate.Date < DateTime.Today) throw new BusinessException("Leave cannot start in the past.");

            e.FromDate = e.FromDate.Date;
            e.ToDate = e.ToDate.Date;
            e.TotalDays = (e.ToDate - e.FromDate).Days + 1;

            if (await _repo.HasOverlapAsync(e.EmployeeId, e.FromDate, e.ToDate, e.LeaveRequestId))
                throw new BusinessException("This leave overlaps with another pending or approved leave.");

            var used = await _repo.GetUsedDaysAsync(e.EmployeeId, e.LeaveTypeId, e.FromDate.Year, e.LeaveRequestId);
            if (used + e.TotalDays > type.DaysPerYear)
                throw new BusinessException($"Leave balance exceeded: you asked for {e.TotalDays} day(s) of {type.Name}, but only {Math.Max(0, type.DaysPerYear - used)} of {type.DaysPerYear} days are left this year ({used} already used or pending).");
        }

        public async Task DecideAsync(int leaveRequestId, bool approve, int? approverEmployeeId)
        {
            var leave = await _repo.GetByIdAsync(leaveRequestId) ?? throw new BusinessException("Leave request not found.");
            if (leave.Status != LeaveStatus.Pending) throw new BusinessException("Only pending requests can be approved or rejected.");
            if (approverEmployeeId.HasValue && approverEmployeeId.Value == leave.EmployeeId)
                throw new BusinessException("You cannot approve your own leave.");

            leave.Status = approve ? LeaveStatus.Approved : LeaveStatus.Rejected;
            leave.ApprovedById = approverEmployeeId;
            await _repo.UpdateAsync(leave);

            // Tell the employee (bell notification + e-mail through the notification queue).
            var period = Period(leave);
            await _notifications.NotifyUserAsync(leave.Employee.UserId,
                $"Leave {leave.Status.ToLower()}: {leave.LeaveType.Name}",
                approve
                    ? $"Your {leave.LeaveType.Name.ToLower()} for {period} has been approved. Enjoy your time off."
                    : $"Your {leave.LeaveType.Name.ToLower()} for {period} has been rejected. Please contact HR for details.",
                "/Leaves");
        }

        // New request: notify every active Admin and HR Manager (except the employee himself).
        private async Task NotifyApproversAsync(int leaveRequestId)
        {
            var leave = await _repo.GetByIdAsync(leaveRequestId);
            if (leave == null) return;
            var approvers = (await _users.GetAllAsync())
                .Where(u => u.IsActive && (u.RoleId == RoleIds.Admin || u.RoleId == RoleIds.HRManager) && u.UserId != leave.Employee.UserId)
                .Select(u => u.UserId).Distinct().ToList();
            foreach (var userId in approvers)
            {
                await _notifications.NotifyUserAsync(userId,
                    $"New leave request: {leave.Employee.User.FullName}",
                    $"{leave.Employee.User.FullName} ({leave.Employee.EmployeeCode}) applied for {leave.LeaveType.Name.ToLower()}, {Period(leave)}. Please approve or reject it.",
                    "/Leaves");
            }
        }

        private static string Period(LeaveRequest l) =>
            l.TotalDays == 1
                ? $"{l.FromDate:dd MMM yyyy} (1 day)"
                : $"{l.FromDate:dd MMM} – {l.ToDate:dd MMM yyyy} ({l.TotalDays} days)";
    }
}
