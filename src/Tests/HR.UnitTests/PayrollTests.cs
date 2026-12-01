using HR.Entities;
using HR.Facade.Implementation;
using HR.Framework;

namespace HR.UnitTests
{
    // Payroll: allowance 10 % and deduction 5 % of basic (PayrollRules), net = basic + allowance - deduction.
    public class PayrollTests
    {
        private readonly FakePayrollRepo _payrolls = new();
        private readonly FakeEmployeeRepo _employees = new();
        private readonly PayrollFacade _facade;

        public PayrollTests()
        {
            _employees.AddAsync(new Employee { EmployeeCode = "EMP-0001", UserId = 1, Salary = 50000 }).Wait();
            _employees.AddAsync(new Employee { EmployeeCode = "EMP-0002", UserId = 2, Salary = 30000 }).Wait();
            _facade = new PayrollFacade(_payrolls, _employees);
        }

        [Fact]
        public async Task Generate_calculates_allowance_deduction_and_net_salary()
        {
            var created = await _facade.GenerateForAllAsync(11, 2026);

            Assert.Equal(2, created);
            var p = _payrolls.Rows.Single(x => x.EmployeeId == 1);
            Assert.Equal(50000m, p.BasicSalary);
            Assert.Equal(50000m * PayrollRules.AllowancePercent / 100m, p.Allowance);   // 5,000
            Assert.Equal(50000m * PayrollRules.DeductionPercent / 100m, p.Deduction);   // 2,500
            Assert.Equal(p.BasicSalary + p.Allowance - p.Deduction, p.NetSalary);        // 52,500
        }

        [Fact]
        public async Task Generate_twice_for_same_month_does_not_create_duplicates()
        {
            await _facade.GenerateForAllAsync(11, 2026);
            var second = await _facade.GenerateForAllAsync(11, 2026);

            Assert.Equal(0, second);
            Assert.Equal(2, _payrolls.Rows.Count);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(13)]
        public async Task Month_must_be_between_1_and_12(int month)
        {
            var ex = await Assert.ThrowsAsync<BusinessException>(() =>
                _facade.AddPayrollAsync(new Payroll { EmployeeId = 1, Month = month, Year = 2026, BasicSalary = 1000 }));
            Assert.Contains("Month", ex.Message);
        }

        [Fact]
        public async Task Net_salary_cannot_be_negative()
        {
            await Assert.ThrowsAsync<BusinessException>(() =>
                _facade.AddPayrollAsync(new Payroll { EmployeeId = 1, Month = 1, Year = 2026, BasicSalary = 1000, Deduction = 5000 }));
        }
    }
}
