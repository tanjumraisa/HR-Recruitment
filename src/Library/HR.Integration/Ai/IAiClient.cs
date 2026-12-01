namespace HR.Integration.Ai
{
    // A file sent together with the prompt (a PDF CV).
    public record AiDocument(byte[] Content, string MediaType);

    public interface IAiClient
    {
        bool IsEnabled { get; }
        string Model { get; }

        // Sends one prompt (optionally with a PDF) and returns the model's text answer.
        Task<string> CompleteAsync(string system, string prompt, AiDocument? document = null, CancellationToken cancellationToken = default);
    }

    public class AiException : Exception
    {
        public AiException(string message, Exception? inner = null) : base(message, inner) { }
    }
}
