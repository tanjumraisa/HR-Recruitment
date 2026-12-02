using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HR.Web.UI.Controllers.Hrms
{
    [Authorize(Roles = RoleNames.HrAdmin)]
    public class TeamsController : CrudController<Team>
    {
        private readonly ITeamMemberFacade _members;

        public TeamsController(ITeamFacade facade, IRecordFacade records, ITeamMemberFacade members) : base(facade, records)
        {
            _members = members;
        }

        // Same list as every module + the members of each team (shown as chips with an "Add member" button).
        public override async Task<IActionResult> Index(string? q, int page = 1, string? export = null)
        {
            var result = await base.Index(q, page, export);
            if (export != "csv")
            {
                var names = await Records.GetLookupAsync(typeof(Employee));
                ViewData["TeamMembers"] = (await _members.GetAllAsync())
                    .GroupBy(m => m.TeamId)
                    .ToDictionary(g => g.Key, g => g.OrderBy(m => m.MemberRole == "Lead" ? 0 : 1).ThenBy(m => m.JoinedOn)
                        .Select(m => (Name: names.TryGetValue(m.EmployeeId, out var n) ? n : "#" + m.EmployeeId, Role: m.MemberRole)).ToList());
            }
            return result;
        }
    }
}
