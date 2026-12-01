using HR.Entities;
using Microsoft.EntityFrameworkCore;

namespace HR.DataAccess
{
    // Tables of the AI Recruitment Assistant.
    public partial class ApplicationDbContext
    {
        public DbSet<AiScreening> AiScreenings { get; set; } = null!;
    }
}
