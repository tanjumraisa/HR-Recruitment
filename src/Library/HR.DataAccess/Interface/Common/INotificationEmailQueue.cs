namespace HR.DataAccess.Interface
{
    // Receives the id of every new Notification row after it is saved.
    // The web project registers a queue + background worker that e-mails the notification to the user.
    // When nothing is registered (API, tests) no e-mail is sent.
    public interface INotificationEmailQueue
    {
        void Enqueue(int notificationId);
    }
}
