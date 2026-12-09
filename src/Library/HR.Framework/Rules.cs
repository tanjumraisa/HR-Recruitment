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

    // Result type of an education record and the matching check for the result value.
    public static class EducationRules
    {
        public const string Cgpa = "CGPA (out of 4)";
        public const string Gpa = "GPA (out of 5)";
        public const string Division = "Division";
        public const string Class = "Class";
        public const string Grade = "Grade";
        public const string Percentage = "Percentage";
        public const string ChoiceList = "CGPA (out of 4)|GPA (out of 5)|Division|Class|Grade|Percentage";

        // Degrees offered in the form, school level first. School level needs an education board.
        public static readonly string[] SchoolLevel = { "SSC", "Dakhil", "O Level", "HSC", "Alim", "A Level" };
        public static readonly string[] Degrees = { "SSC", "Dakhil", "O Level", "HSC", "Alim", "A Level", "Diploma",
            "BSc", "BBA", "BA", "BSS", "BCom", "MBBS", "LLB", "MSc", "MBA", "MA", "MSS", "MCom", "PhD" };
        public static readonly string[] Boards = { "Dhaka", "Rajshahi", "Cumilla", "Jashore", "Chattogram", "Barishal",
            "Sylhet", "Dinajpur", "Mymensingh", "Madrasah", "Technical" };

        public static bool IsSchoolLevel(string? degree) =>
            SchoolLevel.Any(d => d.Equals(degree?.Trim(), StringComparison.OrdinalIgnoreCase));

        public static string NormalizeDegreeName(string? degree)
        {
            var d = (degree ?? "").Trim();
            if (d.Length == 0) throw new BusinessException("Please select the degree.");
            return Degrees.FirstOrDefault(x => x.Equals(d, StringComparison.OrdinalIgnoreCase)) ?? d;
        }

        // "msc" -> "MSc"; board is required for SSC/HSC level and removed for university degrees.
        public static (string Degree, string? Board) NormalizeDegree(string? degree, string? board)
        {
            var d = (degree ?? "").Trim();
            if (d.Length == 0) throw new BusinessException("Please select the degree.");
            d = Degrees.FirstOrDefault(x => x.Equals(d, StringComparison.OrdinalIgnoreCase)) ?? d;
            if (!IsSchoolLevel(d)) return (d, null);
            var b = Boards.FirstOrDefault(x => x.Equals(board?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (b == null) throw new BusinessException($"Please select the education board for {d}.");
            return (d, b);
        }

        private static readonly string[] Places = { "First", "Second", "Third" };
        private static readonly string[] Grades = { "A+", "A", "A-", "B+", "B", "B-", "C+", "C", "D", "F" };

        // Returns the cleaned result (e.g. "3.75", "First", "A+", "78%") or throws BusinessException.
        public static string? Normalize(string? resultType, string? result)
        {
            result = result?.Trim();
            if (string.IsNullOrEmpty(result) || string.IsNullOrEmpty(resultType)) return result;
            switch (resultType)
            {
                case Cgpa: return Number(result, 4, "CGPA must be a number between 0.00 and 4.00 (e.g. 3.75).");
                case Gpa: return Number(result, 5, "GPA must be a number between 0.00 and 5.00 (e.g. 4.50).");
                case Percentage: return Number(result.TrimEnd('%'), 100, "Percentage must be between 0 and 100 (e.g. 78).") + "%";
                case Division:
                case Class:
                    var word = result.ToLowerInvariant() switch { "1st" or "1" => "First", "2nd" or "2" => "Second", "3rd" or "3" => "Third", _ => result };
                    var place = Places.FirstOrDefault(p => p.Equals(word.Split(' ')[0], StringComparison.OrdinalIgnoreCase))
                                ?? throw new BusinessException($"{resultType} must be First, Second or Third.");
                    return place;
                case Grade:
                    return Grades.FirstOrDefault(g => g.Equals(result, StringComparison.OrdinalIgnoreCase))
                           ?? throw new BusinessException("Grade must be one of: " + string.Join(", ", Grades) + ".");
                default:
                    throw new BusinessException("Unknown result type.");
            }
        }

        private static string Number(string text, decimal max, string error)
        {
            if (!decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v) || v < 0 || v > max)
                throw new BusinessException(error);
            return v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
