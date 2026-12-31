using AzureMessage = Azure.Messaging.ServiceBus.ServiceBusMessage;
using Message = PurpleExplorer.Models.Message;

namespace PurpleExplorer.Helpers.Demo;

/// <summary>
///     Sends calls for the <see cref="DemoServiceBus.DefaultConnectionString" /> connection to the demo helper,
///     and every other connection to Azure.
/// </summary>
public class DemoAwareQueueHelper(IQueueHelper azureHelper, IQueueHelper demoHelper) : IQueueHelper
{
    public Task<IList<ServiceBusQueue>> GetQueues(ServiceBusConnectionString connectionString) =>
        For(connectionString).GetQueues(connectionString);

    public Task<ServiceBusQueue> GetQueue(ServiceBusConnectionString connectionString, string queuePath) =>
        For(connectionString).GetQueue(connectionString, queuePath);

    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, string content) =>
        For(connectionString).SendMessage(connectionString, topicPath, content);

    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, AzureMessage message) =>
        For(connectionString).SendMessage(connectionString, topicPath, message);

    public Task<IList<Message>> GetMessages(
        ServiceBusConnectionString connectionString,
        string queueName,
        MessageFetchOptions options) =>
        For(connectionString).GetMessages(connectionString, queueName, options);

    public Task<IList<Message>> GetDlqMessages(
        ServiceBusConnectionString connectionString,
        string queueName,
        MessageFetchOptions options) =>
        For(connectionString).GetDlqMessages(connectionString, queueName, options);

    public Task DeadLetterMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        long sequenceNumber,
        DateTimeOffset expectedCreatedAt) =>
        For(connectionString).DeadLetterMessage(connectionString, queue, sequenceNumber, expectedCreatedAt);

    public Task DeleteMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        bool isDlq,
        DateTimeOffset expectedCreatedAt) =>
        For(connectionString).DeleteMessage(connectionString, queue, message, isDlq, expectedCreatedAt);

    public Task ResubmitDlqMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        DateTimeOffset expectedCreatedAt,
        string? body = null) =>
        For(connectionString).ResubmitDlqMessage(connectionString, queue, message, expectedCreatedAt, body);

    public Task<long> PurgeMessages(ServiceBusConnectionString connectionString, string queue, bool isDlq) =>
        For(connectionString).PurgeMessages(connectionString, queue, isDlq);

    public Task PurgeSelectedMessages(
        ServiceBusConnectionString connectionString,
        string queue,
        bool isDlq,
        IEnumerable<long> sequenceNumbers,
        Action<long> onMessagePurged,
        DateTimeOffset expectedCreatedAt) =>
        For(connectionString).PurgeSelectedMessages(
            connectionString, queue, isDlq, sequenceNumbers, onMessagePurged, expectedCreatedAt);

    public Task<long> TransferDlqMessages(ServiceBusConnectionString connectionString, string queue) =>
        For(connectionString).TransferDlqMessages(connectionString, queue);

    private IQueueHelper For(ServiceBusConnectionString connectionString) =>
        DemoServiceBus.IsDemoConnectionString(connectionString) ? demoHelper : azureHelper;
}
