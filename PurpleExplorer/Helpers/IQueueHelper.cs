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
        MessageFetchOptions options);

    Task<IList<Message>> GetDlqMessages(
        ServiceBusConnectionString connectionString,
        string queueName,
        MessageFetchOptions options);

    /// <summary>Confirms settlement of the selected active message in the identified queue instance.</summary>
    Task DeadLetterMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        long sequenceNumber,
        DateTimeOffset expectedCreatedAt);

    Task DeleteMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        bool isDlq,
        DateTimeOffset expectedCreatedAt);

    /// <param name="body">Replacement payload; null resubmits the original body unchanged.</param>
    Task ResubmitDlqMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        DateTimeOffset expectedCreatedAt,
        string? body = null);
    Task<long> PurgeMessages(ServiceBusConnectionString connectionString, string queue, bool isDlq);

    Task PurgeSelectedMessages(
        ServiceBusConnectionString connectionString,
        string queue,
        bool isDlq,
        IEnumerable<long> sequenceNumbers,
        Action<long> onMessagePurged,
        DateTimeOffset expectedCreatedAt);

    Task<long> TransferDlqMessages(ServiceBusConnectionString connectionString, string queue);
}
