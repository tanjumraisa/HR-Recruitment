using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using Microsoft.AspNetCore.Authorization;

namespace HR.Web.UI.Controllers.Hrms
{
    [Authorize(Roles = RoleNames.Staff)]
    public class CandidateEducationsController : CrudController<CandidateEducation>
    {
        public CandidateEducationsController(ICandidateEducationFacade facade, IRecordFacade records) : base(facade, records)
        {
        }

        // Education has its own simple form: degree list, board only for SSC / HSC level.
        protected override string FormView => "~/Views/Shared/Crud/EducationForm.cshtml";
    }
}
