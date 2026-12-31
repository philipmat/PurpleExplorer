using Azure;
using AzureMessage = Azure.Messaging.ServiceBus.ServiceBusMessage;
using Message = PurpleExplorer.Models.Message;

namespace PurpleExplorer.Helpers;

public class TopicHelper(AppSettings appSettings) : BaseHelper, ITopicHelper
{
    public async Task<IList<ServiceBusTopic>> GetTopicsAndSubscriptions(ServiceBusConnectionString connectionString)
    {
        ServiceBusAdministrationClient client = GetManagementClient(connectionString);
        List<ServiceBusTopic> topics = await GetTopicsWithSubscriptions(client);
        return topics;
    }

    public async Task<ServiceBusSubscription> GetSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName)
    {
        ServiceBusAdministrationClient client = GetManagementClient(connectionString);
        Response<SubscriptionRuntimeProperties>? runtimeInfo =
            await client.GetSubscriptionRuntimePropertiesAsync(topicPath, subscriptionName);

        return new ServiceBusSubscription(runtimeInfo.Value);
    }

    public async Task CreateSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName)
    {
        ServiceBusAdministrationClient client = GetManagementClient(connectionString);
        await client.CreateSubscriptionAsync(topicPath, subscriptionName);
    }

    public async Task DeleteSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName)
    {
        ServiceBusAdministrationClient client = GetManagementClient(connectionString);
        await client.DeleteSubscriptionAsync(topicPath, subscriptionName);
    }

    public async Task<IList<Message>> GetMessagesBySubscription(
        ServiceBusConnectionString connectionString,
        string topicName,
        string subscriptionName,
        MessageFetchOptions options)
    {
        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            topicName,
            subscriptionName,
            new ServiceBusReceiverOptions
            {
                ReceiveMode = ServiceBusReceiveMode.PeekLock
            });

        return await PeekMessages(
            receiver,
            options.MaxCount,
            options.Order,
            isDlq: false);
    }

    public async Task<IList<Message>> GetDlqMessages(
        ServiceBusConnectionString connectionString,
        string topic,
        string subscription,
        MessageFetchOptions options)
    {
        var deadLetterPath = GetSubscriptionPath(topic, subscription, isDlq: true);

        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            deadLetterPath,
            new ServiceBusReceiverOptions
            {
                ReceiveMode = ServiceBusReceiveMode.PeekLock
            });

        return await PeekMessages(
            receiver,
            options.MaxCount,
            options.Order,
            isDlq: true);
    }

    public async Task<NamespaceProperties> GetNamespaceInfo(ServiceBusConnectionString connectionString)
    {
        ServiceBusAdministrationClient client = GetManagementClient(connectionString);
        Response<NamespaceProperties>? result = await client.GetNamespacePropertiesAsync();
        return result.Value;
    }

    public async Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, string content)
    {
        var message = new AzureMessage(content);
        await SendMessage(connectionString, topicPath, message);
    }

    public async Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, AzureMessage message)
    {
        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        ServiceBusSender? sender = client.CreateSender(topicPath);
        await sender.SendMessageAsync(message);
    }

    public async Task DeleteMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        Message message,
        bool isDlq,
        DateTimeOffset expectedCreatedAt)
    {
        string path = GetSubscriptionPath(topicPath, subscriptionPath, isDlq);

        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.PeekLock });
        await DeleteBySequenceNumber(
            receiver,
            appSettings.TopicMessageFetchCount,
            message.SequenceNumber,
            expectedCreatedAt,
            CreateSubscriptionCreationTimeReader(connectionString, topicPath, subscriptionPath));
    }

    public async Task<long> PurgeMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        bool isDlq)
    {
        string path = GetSubscriptionPath(topicPath, subscriptionPath, isDlq);

        long purgedCount = 0;
        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        ServiceBusReceiver? receiver = client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions
            {
                ReceiveMode = ServiceBusReceiveMode.ReceiveAndDelete
            });
        TimeSpan operationTimeout = TimeSpan.FromSeconds(5);
        while (true)
        {
            IReadOnlyList<ServiceBusReceivedMessage>? messages = await receiver.ReceiveMessagesAsync(
                appSettings.TopicMessageFetchCount,
                operationTimeout);
            if (messages == null || messages.Count == 0) break;

            purgedCount += messages.Count;
        }

        return purgedCount;
    }

    public Task PurgeSelectedMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        bool isDlq,
        IEnumerable<long> sequenceNumbers,
        Action<long> onMessagePurged,
        DateTimeOffset expectedCreatedAt)
    {
        string path = GetSubscriptionPath(topicPath, subscriptionPath, isDlq);
        return PurgeSelectedMessages(
            connectionString,
            path,
            appSettings.TopicMessageFetchCount,
            sequenceNumbers,
            onMessagePurged,
            expectedCreatedAt,
            CreateSubscriptionCreationTimeReader(connectionString, topicPath, subscriptionPath));
    }

    public async Task<long> TransferDlqMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath)
    {
        var path = GetSubscriptionPath(topicPath, subscriptionPath, isDlq: true);

        long transferredCount = 0;
        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        ServiceBusReceiver? receiver = client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions
            {
                ReceiveMode = ServiceBusReceiveMode.ReceiveAndDelete
            });
        ServiceBusSender? sender = client.CreateSender(topicPath);

        TimeSpan operationTimeout = TimeSpan.FromSeconds(5);
        while (true)
        {
            IReadOnlyList<ServiceBusReceivedMessage>? messages = await receiver.ReceiveMessagesAsync(
                appSettings.TopicMessageFetchCount,
                operationTimeout);
            if (messages == null || messages.Count == 0) break;

            IEnumerable<AzureMessage> messagesToSend = messages.Select(m => new AzureMessage(m));
            transferredCount += await SendMessagesInBatches(sender, messagesToSend);
        }

        return transferredCount;
    }

    public async Task ResubmitDlqMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        Message message,
        DateTimeOffset expectedCreatedAt,
        string? body = null)
    {
        var path = GetSubscriptionPath(topicPath, subscriptionPath, isDlq: true);

        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.PeekLock });
        await using ServiceBusSender sender = client.CreateSender(topicPath);

        await ResubmitBySequenceNumber(
            receiver,
            sender,
            appSettings.TopicMessageFetchCount,
            message.SequenceNumber,
            expectedCreatedAt,
            CreateSubscriptionCreationTimeReader(connectionString, topicPath, subscriptionPath),
            "topic",
            body);
    }

    public async Task DeadLetterMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        long sequenceNumber,
        DateTimeOffset expectedCreatedAt)
    {
        var path = GetSubscriptionPath(topicPath, subscriptionPath);

        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.PeekLock });
        await DeadLetterBySequenceNumber(
            receiver,
            appSettings.TopicMessageFetchCount,
            sequenceNumber,
            expectedCreatedAt,
            CreateSubscriptionCreationTimeReader(connectionString, topicPath, subscriptionPath));
    }

    internal static string GetSubscriptionPath(string topic, string subscription, bool isDlq = false)
    {
        string path = $"{topic}/Subscriptions/{subscription}";
        return isDlq ? GetDeadLetterPath(path) : path;
    }

    private Func<Task<DateTimeOffset>> CreateSubscriptionCreationTimeReader(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath)
    {
        ServiceBusAdministrationClient? client = null;
        return async () =>
        {
            client ??= GetManagementClient(connectionString);
            return (await client.GetSubscriptionRuntimePropertiesAsync(topicPath, subscriptionPath)).Value.CreatedAt;
        };
    }

    private async Task<ServiceBusTopic> CreateTopicWithSubscriptions(
        ServiceBusAdministrationClient client,
        TopicProperties topicProperties)
    {
        var topic = new ServiceBusTopic(topicProperties);
        IList<ServiceBusSubscription> subscriptions = await GetSubscriptions(client, topicProperties.Name);
        topic.AddSubscriptions(subscriptions.ToArray());
        return topic;
    }

    private async Task<List<ServiceBusTopic>> GetTopicsWithSubscriptions(ServiceBusAdministrationClient client)
    {
        var topicPropertiesList = new List<TopicProperties>();

        AsyncPageable<TopicProperties>? allTopics = client.GetTopicsAsync();
        var count = 0;
        await foreach (TopicProperties topic in allTopics)
        {
            topicPropertiesList.Add(topic);
            count++;
            if (count >= appSettings.TopicListFetchCount)
                break;
        }

        ServiceBusTopic[] topics = await Task.WhenAll(
            topicPropertiesList
                .Select(async topic => await CreateTopicWithSubscriptions(client, topic)));
        return topics.ToList();
    }

    public async Task<ServiceBusTopic> GetTopic(
        ServiceBusConnectionString connectionString,
        string topicPath,
        bool retrieveSubscriptions)
    {
        ServiceBusAdministrationClient client = GetManagementClient(connectionString);
        Response<TopicProperties>? busTopic = await client.GetTopicAsync(topicPath);
        var newTopic = new ServiceBusTopic(busTopic.Value);

        if (retrieveSubscriptions)
        {
            IList<ServiceBusSubscription> subscriptions = await GetSubscriptions(client, newTopic.Name);
            newTopic.AddSubscriptions(subscriptions.ToArray());
        }

        return newTopic;
    }

    private async Task<IList<ServiceBusSubscription>> GetSubscriptions(
        ServiceBusAdministrationClient client,
        string topicPath)
    {
        IList<ServiceBusSubscription> subscriptions = new List<ServiceBusSubscription>();
        AsyncPageable<SubscriptionRuntimeProperties>? topicSubscriptions =
            client.GetSubscriptionsRuntimePropertiesAsync(topicPath);

        await foreach (SubscriptionRuntimeProperties sub in topicSubscriptions)
            subscriptions.Add(new ServiceBusSubscription(sub));

        return subscriptions;
    }
}
