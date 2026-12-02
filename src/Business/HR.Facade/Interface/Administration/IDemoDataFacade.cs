namespace HR.Facade.Interface
{
    public interface IDemoDataFacade
    {
        Task<bool> IsLoadedAsync();
        Task<string> LoadAsync();
        Task<string> LoadTodayAsync();
        Task<string> LoadDemoJobsAsync();
    }
}
