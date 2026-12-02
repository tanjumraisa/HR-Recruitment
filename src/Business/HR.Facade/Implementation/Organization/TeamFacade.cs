using HR.DataAccess.Interface;
using HR.Entities;
using HR.Facade.Interface;

namespace HR.Facade.Implementation
{
    public class TeamFacade : CrudFacade<Team>, ITeamFacade
    {
        private readonly ITeamMemberRepository? _members;

        public TeamFacade(ITeamRepository repo) : base(repo)
        {
        }

        // Used by the app (DI picks the longest constructor): the team lead is added as a member automatically.
        public TeamFacade(ITeamRepository repo, ITeamMemberRepository members) : this(repo)
        {
            _members = members;
        }

        protected override string? UniqueProperty => nameof(Team.Name);

        protected override Task AfterAddAsync(Team team) => EnsureLeadIsMemberAsync(team);

        protected override Task AfterUpdateAsync(Team team, Team existing) => EnsureLeadIsMemberAsync(team);

        private async Task EnsureLeadIsMemberAsync(Team team)
        {
            if (_members == null || team.LeadEmployeeId is not int lead || lead <= 0) return;
            var current = (await _members.GetAllAsync()).FirstOrDefault(m => m.TeamId == team.TeamId && m.EmployeeId == lead);
            if (current == null)
                await _members.AddAsync(new TeamMember { TeamId = team.TeamId, EmployeeId = lead, MemberRole = "Lead", JoinedOn = DateTime.Today });
            else if (current.MemberRole != "Lead")
            {
                current.MemberRole = "Lead";
                await _members.UpdateAsync(current);
            }
        }
    }
}
