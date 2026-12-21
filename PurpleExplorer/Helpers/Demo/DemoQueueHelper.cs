using Message = PurpleExplorer.Models.Message;
using AzureMessage = Azure.Messaging.ServiceBus.ServiceBusMessage;

namespace PurpleExplorer.Helpers.Demo;

/// <summary><see cref="IQueueHelper" /> backed by <see cref="DemoServiceBus" /> instead of Azure.</summary>
public class DemoQueueHelper(DemoServiceBus serviceBus, AppSettings appSettings) : IQueueHelper
{
    public Task<IList<ServiceBusQueue>> GetQueues(ServiceBusConnectionString connectionString) =>
        serviceBus.ExecuteAsync<IList<ServiceBusQueue>>(
            connectionString,
            demoNamespace => demoNamespace.Queues.Values
                .Take(appSettings.QueueListFetchCount)
                .Select(ToQueue)
                .ToList());

    public Task<ServiceBusQueue> GetQueue(ServiceBusConnectionString connectionString, string queuePath) =>
        serviceBus.ExecuteAsync(connectionString, demoNamespace => ToQueue(demoNamespace.GetQueue(queuePath)));

    public Task SendMessage(ServiceBusConnectionString connectionString, string queueName, string content) =>
        SendMessage(connectionString, queueName, new AzureMessage(content));

    public Task SendMessage(ServiceBusConnectionString connectionString, string queueName, AzureMessage message) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
                demoNamespace.GetQueue(queueName).Enqueue(DemoMessage.FromAzureMessage(message)));

    public Task<IList<Message>> GetMessages(
        ServiceBusConnectionString connectionString,
        string queueName,
        bool retrieveAll = false) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace => demoNamespace
                .GetQueue(queueName)
                .Peek(
                    false,
                    retrieveAll ? null : appSettings.QueueMessageFetchCount,
                    appSettings.MessageFetchOrder));

    public Task<IList<Message>> GetDlqMessages(
        ServiceBusConnectionString connectionString,
        string queueName,
        bool retrieveAll = false) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace => demoNamespace
                .GetQueue(queueName)
                .Peek(
                    true,
                    retrieveAll ? null : appSettings.QueueMessageFetchCount,
                    appSettings.MessageFetchOrder));

    public Task DeadletterMessage(ServiceBusConnectionString connectionString, string queue, Message message) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
                demoNamespace.GetQueue(queue).DeadLetter(message.MessageId));

    public Task DeleteMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        bool isDlq) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
                demoNamespace.GetQueue(queue).Remove(isDlq, message.SequenceNumber));

    public Task ResubmitDlqMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        string? body = null) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
            {
                DemoEntity demoQueue = demoNamespace.GetQueue(queue);
                demoQueue.Enqueue(demoQueue.TakeDeadLetter(message.SequenceNumber).ToResubmittedMessage(body));
            });

    public Task<long> PurgeMessages(ServiceBusConnectionString connectionString, string queue, bool isDlq) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace => demoNamespace.GetQueue(queue).Clear(isDlq),
            DemoServiceBus.BulkLatencyMilliseconds);

    public async Task PurgeSelectedMessages(
        ServiceBusConnectionString connectionString,
        string queue,
        bool isDlq,
        IEnumerable<long> sequenceNumbers,
        Action<long> onMessagePurged)
    {
        IList<long> purged = await serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace => demoNamespace.GetQueue(queue).RemoveSelected(isDlq, sequenceNumbers),
            DemoServiceBus.BulkLatencyMilliseconds);

        foreach (long sequenceNumber in purged)
            onMessagePurged(sequenceNumber);
    }

    public Task<long> TransferDlqMessages(ServiceBusConnectionString connectionString, string queue) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
            {
                DemoEntity demoQueue = demoNamespace.GetQueue(queue);
                IList<DemoMessage> messages = demoQueue.TakeAllDeadLetters();
                foreach (DemoMessage message in messages)
                    demoQueue.Enqueue(message.ToResubmittedMessage());
                return (long)messages.Count;
            },
            DemoServiceBus.BulkLatencyMilliseconds);

    private static ServiceBusQueue ToQueue(DemoEntity queue) =>
        new(
            ServiceBusModelFactory.QueueRuntimeProperties(
                queue.Name,
                queue.ActiveMessageCount,
                0,
                queue.DeadLetterMessageCount,
                0,
                0,
                queue.ActiveMessageCount + queue.DeadLetterMessageCount,
                queue.SizeInBytes,
                queue.CreatedAt,
                queue.CreatedAt,
                DateTimeOffset.UtcNow));
}
