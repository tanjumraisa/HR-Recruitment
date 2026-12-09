using HR.DataAccess.Interface;
using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;

namespace HR.Facade.Implementation
{
    public class CandidateEducationFacade : CrudFacade<CandidateEducation>, ICandidateEducationFacade
    {
        public CandidateEducationFacade(ICandidateEducationRepository repo) : base(repo)
        {
        }

        // The result must match the selected result type (CGPA 0-4, GPA 0-5, Division/Class First-Third, Grade, Percentage).
        protected override Task ValidateAsync(CandidateEducation e, CandidateEducation? existing)
        {
            e.Degree = EducationRules.NormalizeDegreeName(e.Degree);   // candidates have no board column
            e.Result = EducationRules.Normalize(e.ResultType, e.Result);
            return Task.CompletedTask;
        }
    }
}
