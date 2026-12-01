using HR.DataAccess.Interface;
using HR.Entities;
using Microsoft.EntityFrameworkCore;

namespace HR.DataAccess.Implementation
{
    public class AiScreeningRepository : Repository<AiScreening>, IAiScreeningRepository
    {
        public AiScreeningRepository(ApplicationDbContext dbContext) : base(dbContext) { }

        public async Task<AiScreening?> GetLatestAsync(int applicationId) =>
            await _dbSet.AsNoTracking()
                .Where(x => x.ApplicationId == applicationId)
                .OrderByDescending(x => x.AiScreeningId)
                .FirstOrDefaultAsync();

        public async Task<Dictionary<int, AiScreening>> GetLatestForAllAsync()
        {
            var all = await _dbSet.AsNoTracking().OrderByDescending(x => x.AiScreeningId).ToListAsync();
            return all.GroupBy(x => x.ApplicationId).ToDictionary(g => g.Key, g => g.First());
        }
    }
}
