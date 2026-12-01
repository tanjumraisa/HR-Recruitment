using System.Threading.Channels;
using HR.DataAccess.Interface;

namespace HR.Web.UI.Services
{
    // In-memory queue between "notification saved" and "e-mail sent".
    // The request finishes immediately; NotificationEmailWorker sends the e-mail in the background.
    public class NotificationEmailQueue : INotificationEmailQueue
    {
        private readonly Channel<int> _channel = Channel.CreateBounded<int>(new BoundedChannelOptions(1000)
        {
            FullMode = BoundedChannelFullMode.DropOldest
        });

        public void Enqueue(int notificationId) => _channel.Writer.TryWrite(notificationId);

        public IAsyncEnumerable<int> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);
    }
}
