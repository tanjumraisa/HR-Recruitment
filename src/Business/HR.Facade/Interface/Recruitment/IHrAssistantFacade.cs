namespace HR.Facade.Interface
{
    // One message of the chat: Role = "user" or "assistant".
    public record ChatTurn(string Role, string Text);

    // HR Copilot: answers HR questions using a live snapshot of the database (attendance, leave, payroll, recruitment).
    public interface IHrAssistantFacade
    {
        bool IsEnabled { get; }
        Task<string> AskAsync(string question, IReadOnlyList<ChatTurn> history);
    }
}
