using HR.DataAccess.Interface;
using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;

namespace HR.Facade.Implementation
{
    public class EmployeeEducationFacade : CrudFacade<EmployeeEducation>, IEmployeeEducationFacade
    {
        public EmployeeEducationFacade(IEmployeeEducationRepository repo) : base(repo)
        {
        }

        // The result must match the selected result type (CGPA 0-4, GPA 0-5, Division/Class First-Third, Grade, Percentage).
        protected override Task ValidateAsync(EmployeeEducation e, EmployeeEducation? existing)
        {
            (e.Degree, e.Board) = EducationRules.NormalizeDegree(e.Degree, e.Board);
            e.Result = EducationRules.Normalize(e.ResultType, e.Result);
            return Task.CompletedTask;
        }
    }
}
