using AzureMessage = Azure.Messaging.ServiceBus.ServiceBusMessage;
using Message = PurpleExplorer.Models.Message;

namespace PurpleExplorer.Helpers.Demo;

/// <summary><see cref="ITopicHelper" /> backed by <see cref="DemoServiceBus" /> instead of Azure.</summary>
public class DemoTopicHelper(DemoServiceBus serviceBus, AppSettings appSettings) : ITopicHelper
{
    public Task<NamespaceProperties> GetNamespaceInfo(ServiceBusConnectionString connectionString) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace => ServiceBusModelFactory.NamespaceProperties(
                demoNamespace.Name,
                demoNamespace.CreatedTime,
                demoNamespace.CreatedTime,
                MessagingSku.Standard,
                0,
                string.Empty));

    public Task<IList<ServiceBusTopic>> GetTopicsAndSubscriptions(ServiceBusConnectionString connectionString) =>
        serviceBus.ExecuteAsync<IList<ServiceBusTopic>>(
            connectionString,
            demoNamespace => demoNamespace.Topics.Values
                .Take(appSettings.TopicListFetchCount)
                .Select(topic => ToTopic(topic, true))
                .ToList());

    public Task<ServiceBusTopic> GetTopic(
        ServiceBusConnectionString connectionString,
        string topicPath,
        bool retrieveSubscriptions) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
                ToTopic(demoNamespace.GetTopic(topicPath), retrieveSubscriptions));

    public Task<ServiceBusSubscription> GetSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
                ToSubscription(topicPath, demoNamespace.GetSubscription(topicPath, subscriptionName)));

    public Task CreateSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
                demoNamespace.CreateSubscription(topicPath, subscriptionName));

    public Task DeleteSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
                demoNamespace.DeleteSubscription(topicPath, subscriptionName));

    public Task<IList<Message>> GetDlqMessages(
        ServiceBusConnectionString connectionString,
        string topic,
        string subscription,
        MessageFetchOptions options) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace => demoNamespace
                .GetSubscription(topic, subscription)
                .Peek(
                    true,
                    options.MaxCount,
                    options.Order));

    public Task<IList<Message>> GetMessagesBySubscription(
        ServiceBusConnectionString connectionString,
        string topicName,
        string subscriptionName,
        MessageFetchOptions options) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace => demoNamespace
                .GetSubscription(topicName, subscriptionName)
                .Peek(
                    false,
                    options.MaxCount,
                    options.Order));

    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, string content) =>
        SendMessage(connectionString, topicPath, new AzureMessage(content));

    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, AzureMessage message) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
                demoNamespace.Send(topicPath, DemoMessage.FromAzureMessage(message)));

    public Task DeleteMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        Message message,
        bool isDlq,
        DateTimeOffset expectedCreatedAt) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
                demoNamespace.GetSubscription(topicPath, subscriptionPath).Remove(isDlq, message.SequenceNumber, expectedCreatedAt));

    public Task<long> PurgeMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        bool isDlq) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace => demoNamespace.GetSubscription(topicPath, subscriptionPath).Clear(isDlq),
            DemoServiceBus.BulkLatencyMilliseconds);

    public async Task PurgeSelectedMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        bool isDlq,
        IEnumerable<long> sequenceNumbers,
        Action<long> onMessagePurged,
        DateTimeOffset expectedCreatedAt)
    {
        IList<long> purged = await serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace => demoNamespace.GetSubscription(topicPath, subscriptionPath)
                .RemoveSelected(isDlq, sequenceNumbers, expectedCreatedAt),
            DemoServiceBus.BulkLatencyMilliseconds);

        foreach (long sequenceNumber in purged)
            onMessagePurged(sequenceNumber);
    }

    // Like the real helper, DLQ messages are sent back to the topic, so every subscription receives a copy.
    public Task<long> TransferDlqMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
            {
                IList<DemoMessage> messages =
                    demoNamespace.GetSubscription(topicPath, subscriptionPath).TakeAllDeadLetters();
                foreach (DemoMessage message in messages)
                    demoNamespace.Send(topicPath, message.ToResubmittedMessage());
                return (long)messages.Count;
            },
            DemoServiceBus.BulkLatencyMilliseconds);

    public Task ResubmitDlqMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        Message message,
        DateTimeOffset expectedCreatedAt,
        string? body = null) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
            {
                DemoMessage deadLetter = demoNamespace.GetSubscription(topicPath, subscriptionPath)
                    .TakeDeadLetter(message.SequenceNumber, expectedCreatedAt);
                demoNamespace.Send(topicPath, deadLetter.ToResubmittedMessage(body));
            });

    public Task DeadLetterMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        long sequenceNumber,
        DateTimeOffset expectedCreatedAt) =>
        serviceBus.ExecuteAsync(
            connectionString,
            demoNamespace =>
                demoNamespace.GetSubscription(topicPath, subscriptionPath).DeadLetter(sequenceNumber, expectedCreatedAt));

    private static ServiceBusTopic ToTopic(DemoTopic topic, bool retrieveSubscriptions)
    {
        var result = new ServiceBusTopic { Name = topic.Name };
        if (retrieveSubscriptions)
            result.AddSubscriptions(
                topic.Subscriptions.Values
                    .Select(subscription => ToSubscription(topic.Name, subscription))
                    .ToArray());

        return result;
    }

    private static ServiceBusSubscription ToSubscription(string topicName, DemoEntity subscription) =>
        new(
            ServiceBusModelFactory.SubscriptionRuntimeProperties(
                topicName,
                subscription.Name,
                subscription.ActiveMessageCount,
                subscription.DeadLetterMessageCount,
                0,
                0,
                subscription.ActiveMessageCount + subscription.DeadLetterMessageCount,
                subscription.CreatedAt,
                subscription.CreatedAt,
                DateTimeOffset.UtcNow));
}
