namespace HR.Facade.Interface
{
    // One message of the chat: Role = "user" or "assistant".
    public record ChatTurn(string Role, string Text);

    // What the signed-in user is allowed to see. The controller fills it from the user's permissions,
    // and the Copilot only puts those parts of the database into the AI prompt.
    public record CopilotAccess(bool Employees, bool Salaries, bool Attendance, bool Leave, bool Recruitment)
    {
        public static readonly CopilotAccess Full = new(true, true, true, true, true);
    }

    // HR Copilot: answers HR questions using a live snapshot of the database (attendance, leave, payroll, recruitment).
    public interface IHrAssistantFacade
    {
        bool IsEnabled { get; }
        Task<string> AskAsync(string question, IReadOnlyList<ChatTurn> history, CopilotAccess? access = null);
    }
}
