using Message = PurpleExplorer.Models.Message;
using AzureMessage = Azure.Messaging.ServiceBus.ServiceBusMessage;

namespace PurpleExplorer.Helpers;

public interface IQueueHelper
{
    Task<IList<ServiceBusQueue>> GetQueues(ServiceBusConnectionString connectionString);
    Task<ServiceBusQueue> GetQueue(ServiceBusConnectionString connectionString, string queuePath);
    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, string content);
    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, AzureMessage message);

    Task<IList<Message>> GetMessages(
        ServiceBusConnectionString connectionString,
        string queueName,
        bool retrieveAll = false);

    Task<IList<Message>> GetDlqMessages(
        ServiceBusConnectionString connectionString,
        string queueName,
        bool retrieveAll = false);

    Task DeadletterMessage(ServiceBusConnectionString connectionString, string queue, Message message);

    Task DeleteMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        bool isDlq);

    /// <param name="body">Replacement payload; null resubmits the original body unchanged.</param>
    Task ResubmitDlqMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        string? body = null);
    Task<long> PurgeMessages(ServiceBusConnectionString connectionString, string queue, bool isDlq);

    Task PurgeSelectedMessages(
        ServiceBusConnectionString connectionString,
        string queue,
        bool isDlq,
        IEnumerable<long> sequenceNumbers,
        Action<long> onMessagePurged);

    Task<long> TransferDlqMessages(ServiceBusConnectionString connectionString, string queue);
}
