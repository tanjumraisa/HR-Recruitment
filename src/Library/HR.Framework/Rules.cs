namespace HR.Framework
{
    public static class PayrollRules
    {
        public const decimal AllowancePercent = 10m;   // house + medical allowance on basic
        public const decimal DeductionPercent = 5m;    // tax / provident fund on basic
        public const int WorkingDaysPerMonth = 26;     // used to get the daily rate
    }

    public static class AttendanceRules
    {
        public static readonly TimeSpan OfficeStart = new(9, 30, 0);
        public static readonly TimeSpan GracePeriod = TimeSpan.FromMinutes(10);
        public const int LatesPerHalfDayCut = 3;       // every 3 late check-ins = 0.5 day salary cut
        public const int FrequentAbsenceLimit = 3;     // more than 3 absences in 30 days = HR alert
    }

    // Result of the salary rule engine for one employee and one month.
    public record PayBreakdown(decimal Basic, decimal Allowance, decimal StatutoryDeduction, int AbsentDays, decimal AbsenceDeduction,
                               int LateCount, decimal LateDeductionDays, decimal LateDeduction)
    {
        public decimal DailyRate => Math.Round(Basic / PayrollRules.WorkingDaysPerMonth, 2);
        public decimal TotalDeduction => StatutoryDeduction + AbsenceDeduction + LateDeduction;
        public decimal Net => Basic + Allowance - TotalDeduction;
    }

    // Pure business rules (no database) so they are easy to unit test:
    //   net = basic + 10% allowance - 5% statutory - unpaid absent days - (lates / 3) x half day
    public static class PayrollCalculator
    {
        public static PayBreakdown Calculate(decimal basic, int absentDays, int lateCount)
        {
            if (basic < 0) throw new BusinessException("Basic salary cannot be negative.");
            absentDays = Math.Clamp(absentDays, 0, PayrollRules.WorkingDaysPerMonth);
            lateCount = Math.Max(0, lateCount);

            var daily = basic / PayrollRules.WorkingDaysPerMonth;
            var allowance = Math.Round(basic * PayrollRules.AllowancePercent / 100m, 2);
            var statutory = Math.Round(basic * PayrollRules.DeductionPercent / 100m, 2);
            var absence = Math.Round(daily * absentDays, 2);
            var lateDays = (lateCount / AttendanceRules.LatesPerHalfDayCut) * 0.5m;
            var late = Math.Round(daily * lateDays, 2);

            // never cut more than the gross amount
            var maxCut = basic + allowance - statutory;
            if (absence + late > maxCut) { absence = Math.Min(absence, maxCut); late = Math.Max(0, maxCut - absence); }
            return new PayBreakdown(basic, allowance, statutory, absentDays, absence, lateCount, lateDays, late);
        }
    }
}
