using HR.Framework;

namespace HR.UnitTests
{
    // Attendance -> payroll rule engine (PayrollCalculator).
    public class PayrollRulesTests
    {
        [Fact]
        public void Perfect_attendance_gets_only_statutory_deduction()
        {
            var p = PayrollCalculator.Calculate(52000m, 0, 0);
            Assert.Equal(5200m, p.Allowance);
            Assert.Equal(2600m, p.TotalDeduction);
            Assert.Equal(54600m, p.Net);
        }

        [Fact]
        public void Each_absent_day_is_unpaid()
        {
            var p = PayrollCalculator.Calculate(52000m, 2, 0); // daily rate 52000 / 26 = 2000
            Assert.Equal(4000m, p.AbsenceDeduction);
            Assert.Equal(54600m - 4000m, p.Net);
        }

        [Theory]
        [InlineData(2, 0)]     // fewer than 3 lates: warning only
        [InlineData(3, 0.5)]   // 3 lates = half day
        [InlineData(7, 1.0)]   // 6 lates = 1 day, the 7th waits for the next block
        public void Every_three_lates_cut_half_a_day(int lates, double days)
        {
            var p = PayrollCalculator.Calculate(52000m, 0, lates);
            Assert.Equal((decimal)days, p.LateDeductionDays);
            Assert.Equal((decimal)days * 2000m, p.LateDeduction);
        }

        [Fact]
        public void Net_salary_never_goes_negative()
        {
            var p = PayrollCalculator.Calculate(26000m, 40, 30);
            Assert.True(p.Net >= 0);
        }
    }
}
