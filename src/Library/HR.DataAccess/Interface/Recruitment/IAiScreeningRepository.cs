using HR.Entities;

namespace HR.DataAccess.Interface
{
    public interface IAiScreeningRepository : IRepository<AiScreening>
    {
        Task<AiScreening?> GetLatestAsync(int applicationId);

        // ApplicationId -> latest match score
        Task<Dictionary<int, AiScreening>> GetLatestForAllAsync();
    }
}
