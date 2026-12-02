using HR.Framework;

namespace HR.UnitTests
{
    // Education result must match its result type.
    public class EducationRulesTests
    {
        [Theory]
        [InlineData(EducationRules.Cgpa, "3.756", "3.76")]
        [InlineData(EducationRules.Gpa, "5", "5.00")]
        [InlineData(EducationRules.Percentage, "78%", "78.00%")]
        [InlineData(EducationRules.Division, "1st", "First")]
        [InlineData(EducationRules.Class, "second class", "Second")]
        [InlineData(EducationRules.Grade, "a+", "A+")]
        public void Valid_results_are_normalized(string type, string input, string expected)
        {
            Assert.Equal(expected, EducationRules.Normalize(type, input));
        }

        [Theory]
        [InlineData(EducationRules.Cgpa, "4.5")]     // CGPA is out of 4
        [InlineData(EducationRules.Gpa, "abc")]
        [InlineData(EducationRules.Percentage, "120")]
        [InlineData(EducationRules.Division, "Fourth")]
        [InlineData(EducationRules.Grade, "E")]
        public void Results_that_do_not_match_the_type_are_rejected(string type, string input)
        {
            Assert.Throws<BusinessException>(() => EducationRules.Normalize(type, input));
        }

        [Fact]
        public void Empty_result_is_allowed()
        {
            Assert.Null(EducationRules.Normalize(EducationRules.Cgpa, null));
        }
    }
}
