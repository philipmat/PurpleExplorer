using AzureMessage = Azure.Messaging.ServiceBus.ServiceBusMessage;

namespace PurpleExplorer.Helpers;

public interface ITopicHelper
{
    public Task<NamespaceProperties> GetNamespaceInfo(ServiceBusConnectionString connectionString);
    public Task<IList<ServiceBusTopic>> GetTopicsAndSubscriptions(ServiceBusConnectionString connectionString);

    public Task<ServiceBusTopic> GetTopic(
        ServiceBusConnectionString connectionString,
        string topicPath,
        bool retrieveSubscriptions);

    public Task<ServiceBusSubscription> GetSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName);

    public Task CreateSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName);

    public Task DeleteSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName);

    public Task<IList<Message>> GetDlqMessages(
        ServiceBusConnectionString connectionString,
        string topic,
        string subscription,
        MessageFetchOptions options);

    public Task<IList<Message>> GetMessagesBySubscription(
        ServiceBusConnectionString connectionString,
        string topicName,
        string subscriptionName,
        MessageFetchOptions options);

    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, string content);
    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, AzureMessage message);

    public Task DeleteMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        Message message,
        bool isDlq,
        DateTimeOffset expectedCreatedAt);

    public Task<long> PurgeMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        bool isDlq);

    public Task PurgeSelectedMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        bool isDlq,
        IEnumerable<long> sequenceNumbers,
        Action<long> onMessagePurged,
        DateTimeOffset expectedCreatedAt);

    public Task<long> TransferDlqMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath);

    /// <param name="body">Replacement payload; null resubmits the original body unchanged.</param>
    public Task ResubmitDlqMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        Message message,
        DateTimeOffset expectedCreatedAt,
        string? body = null);

    /// <summary>Confirms settlement of the selected active message in the identified subscription instance.</summary>
    public Task DeadLetterMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        long sequenceNumber,
        DateTimeOffset expectedCreatedAt);
}
