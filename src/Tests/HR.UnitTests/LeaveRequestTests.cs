using HR.Entities;
using HR.Facade.Implementation;
using HR.Framework;

namespace HR.UnitTests
{
    // Business rules of leave requests: dates, overlap, balance, approval and notifications.
    public class LeaveRequestTests
    {
        private readonly FakeUserRepo _users = new();
        private readonly FakeEmployeeRepo _employees = new();
        private readonly FakeLeaveTypeRepo _types = new();
        private readonly FakeLeaveRepo _leaves;
        private readonly FakeNotifications _notifications = new();
        private readonly LeaveRequestFacade _facade;

        // Test data: admin (user 1), HR manager (user 2), employee Nusrat (user 3, employee 1), casual leave 10 days/year.
        public LeaveRequestTests()
        {
            _users.AddAsync(new User { FullName = "HR Raisa", Email = "admin@test", RoleId = RoleIds.Admin, IsActive = true }).Wait();
            _users.AddAsync(new User { FullName = "HR Manager", Email = "hr@test", RoleId = RoleIds.HRManager, IsActive = true }).Wait();
            _users.AddAsync(new User { FullName = "Nusrat Jahan", Email = "nusrat@test", RoleId = RoleIds.Employee, IsActive = true }).Wait();
            _employees.AddAsync(new Employee { EmployeeCode = "EMP-0001", UserId = 3, Salary = 40000 }).Wait();
            _types.AddAsync(new LeaveType { Name = "Casual Leave", DaysPerYear = 10 }).Wait();
            _leaves = new FakeLeaveRepo(_employees, _users, _types);
            _facade = new LeaveRequestFacade(_leaves, _types, _notifications, _users);
        }

        private static DateTime Day(int daysFromToday) => DateTime.Today.AddDays(daysFromToday);

        private static LeaveRequest Request(int from, int to) =>
            new() { EmployeeId = 1, LeaveTypeId = 1, FromDate = Day(from), ToDate = Day(to), Reason = "Family program" };

        [Fact]
        public async Task Valid_request_is_saved_as_pending_with_correct_days()
        {
            await _facade.AddLeaveRequestAsync(Request(5, 7));

            var saved = Assert.Single(_leaves.Rows);
            Assert.Equal(LeaveStatus.Pending, saved.Status);
            Assert.Equal(3, saved.TotalDays);
        }

        [Fact]
        public async Task End_date_before_start_date_is_rejected()
        {
            var ex = await Assert.ThrowsAsync<BusinessException>(() => _facade.AddLeaveRequestAsync(Request(5, 3)));
            Assert.Contains("End date", ex.Message);
        }

        [Fact]
        public async Task Leave_cannot_start_in_the_past()
        {
            var ex = await Assert.ThrowsAsync<BusinessException>(() => _facade.AddLeaveRequestAsync(Request(-2, 1)));
            Assert.Contains("past", ex.Message);
        }

        [Fact]
        public async Task Overlapping_leave_is_rejected()
        {
            await _facade.AddLeaveRequestAsync(Request(5, 7));

            var ex = await Assert.ThrowsAsync<BusinessException>(() => _facade.AddLeaveRequestAsync(Request(6, 8)));
            Assert.Contains("overlaps", ex.Message);
        }

        [Fact]
        public async Task Leave_balance_cannot_be_exceeded()
        {
            await _facade.AddLeaveRequestAsync(Request(10, 17));   // 8 days used

            var ex = await Assert.ThrowsAsync<BusinessException>(() => _facade.AddLeaveRequestAsync(Request(20, 22)));   // +3 = 11 > 10
            Assert.Contains("balance exceeded", ex.Message);
        }

        [Fact]
        public async Task New_request_notifies_admin_and_hr_manager_but_not_the_employee()
        {
            await _facade.AddLeaveRequestAsync(Request(5, 6));

            var receivers = _notifications.Sent.Select(n => n.UserId).ToList();
            Assert.Equal(new[] { 1, 2 }, receivers.OrderBy(x => x));
            Assert.All(_notifications.Sent, n => Assert.Contains("Nusrat Jahan", n.Title));
        }

        [Fact]
        public async Task Approving_leave_changes_status_and_notifies_the_employee()
        {
            await _facade.AddLeaveRequestAsync(Request(5, 6));
            _notifications.Sent.Clear();

            await _facade.DecideAsync(1, approve: true, approverEmployeeId: null);

            Assert.Equal(LeaveStatus.Approved, _leaves.Rows[0].Status);
            var note = Assert.Single(_notifications.Sent);
            Assert.Equal(3, note.UserId);
            Assert.Contains("approved", note.Title);
        }

        [Fact]
        public async Task Rejecting_leave_notifies_the_employee()
        {
            await _facade.AddLeaveRequestAsync(Request(5, 6));
            _notifications.Sent.Clear();

            await _facade.DecideAsync(1, approve: false, approverEmployeeId: null);

            Assert.Equal(LeaveStatus.Rejected, _leaves.Rows[0].Status);
            Assert.Contains("rejected", Assert.Single(_notifications.Sent).Title);
        }

        [Fact]
        public async Task Employee_cannot_approve_own_leave()
        {
            await _facade.AddLeaveRequestAsync(Request(5, 6));

            var ex = await Assert.ThrowsAsync<BusinessException>(() => _facade.DecideAsync(1, true, approverEmployeeId: 1));
            Assert.Contains("own leave", ex.Message);
        }

        [Fact]
        public async Task Only_pending_leave_can_be_decided()
        {
            await _facade.AddLeaveRequestAsync(Request(5, 6));
            await _facade.DecideAsync(1, true, null);

            await Assert.ThrowsAsync<BusinessException>(() => _facade.DecideAsync(1, false, null));
        }
    }
}
