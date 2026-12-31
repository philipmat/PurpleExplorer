using Azure;
using AzureMessage = Azure.Messaging.ServiceBus.ServiceBusMessage;
using Message = PurpleExplorer.Models.Message;

namespace PurpleExplorer.Helpers;

public class QueueHelper(AppSettings appSettings) : BaseHelper, IQueueHelper
{
    public async Task<IList<ServiceBusQueue>> GetQueues(ServiceBusConnectionString connectionString)
    {
        ServiceBusAdministrationClient client = GetManagementClient(connectionString);
        List<ServiceBusQueue> queues = await GetQueues(client);
        return queues;
    }

    public async Task SendMessage(ServiceBusConnectionString connectionString, string queueName, string content)
    {
        var message = new AzureMessage(content);
        await SendMessage(connectionString, queueName, message);
    }

    public async Task SendMessage(ServiceBusConnectionString connectionString, string queueName, AzureMessage message)
    {
        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        ServiceBusSender? sender = client.CreateSender(queueName);
        await sender.SendMessageAsync(message);
    }

    public async Task<IList<Message>> GetMessages(
        ServiceBusConnectionString connectionString,
        string queueName,
        MessageFetchOptions options)
    {
        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            queueName,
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
        string queueName,
        MessageFetchOptions options)
    {
        var deadletterPath = $"{queueName}/$DeadLetterQueue";

        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            deadletterPath,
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

    public async Task DeadLetterMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        long sequenceNumber,
        DateTimeOffset expectedCreatedAt)
    {
        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            queue,
            new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.PeekLock });
        await DeadLetterBySequenceNumber(
            receiver,
            appSettings.QueueMessageFetchCount,
            sequenceNumber,
            expectedCreatedAt,
            CreateQueueCreationTimeReader(connectionString, queue));
    }

    public async Task DeleteMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        bool isDlq,
        DateTimeOffset expectedCreatedAt)
    {
        string path = isDlq ? $"{queue}/$DeadLetterQueue" : queue;

        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.PeekLock });
        await DeleteBySequenceNumber(
            receiver,
            appSettings.QueueMessageFetchCount,
            message.SequenceNumber,
            expectedCreatedAt,
            CreateQueueCreationTimeReader(connectionString, queue));
    }

    public async Task ResubmitDlqMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        DateTimeOffset expectedCreatedAt,
        string? body = null)
    {
        var path = $"{queue}/$DeadLetterQueue";

        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.PeekLock });
        await using ServiceBusSender sender = client.CreateSender(queue);

        await ResubmitBySequenceNumber(
            receiver,
            sender,
            appSettings.QueueMessageFetchCount,
            message.SequenceNumber,
            expectedCreatedAt,
            CreateQueueCreationTimeReader(connectionString, queue),
            "queue",
            body);
    }

    public async Task<long> PurgeMessages(ServiceBusConnectionString connectionString, string queue, bool isDlq)
    {
        string path = isDlq ? $"{queue}/$DeadLetterQueue" : queue;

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
                appSettings.QueueMessageFetchCount,
                operationTimeout);
            if (messages == null || messages.Count == 0) break;

            purgedCount += messages.Count;
        }

        return purgedCount;
    }

    public Task PurgeSelectedMessages(
        ServiceBusConnectionString connectionString,
        string queue,
        bool isDlq,
        IEnumerable<long> sequenceNumbers,
        Action<long> onMessagePurged,
        DateTimeOffset expectedCreatedAt)
    {
        string path = isDlq ? $"{queue}/$DeadLetterQueue" : queue;
        return PurgeSelectedMessages(
            connectionString,
            path,
            appSettings.QueueMessageFetchCount,
            sequenceNumbers,
            onMessagePurged,
            expectedCreatedAt,
            CreateQueueCreationTimeReader(connectionString, queue));
    }

    public async Task<long> TransferDlqMessages(ServiceBusConnectionString connectionString, string queuePath)
    {
        var path = $"{queuePath}/$DeadLetterQueue";

        long transferredCount = 0;
        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        ServiceBusReceiver? receiver = client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions
            {
                ReceiveMode = ServiceBusReceiveMode.ReceiveAndDelete
            });
        ServiceBusSender? sender = client.CreateSender(queuePath);

        TimeSpan operationTimeout = TimeSpan.FromSeconds(5);
        while (true)
        {
            IReadOnlyList<ServiceBusReceivedMessage>? messages = await receiver.ReceiveMessagesAsync(
                appSettings.QueueMessageFetchCount,
                operationTimeout);
            if (messages == null || messages.Count == 0) break;

            IEnumerable<AzureMessage> messagesToSend = messages.Select(m => new AzureMessage(m));
            transferredCount += await SendMessagesInBatches(sender, messagesToSend);
        }

        return transferredCount;
    }

    public async Task<ServiceBusQueue> GetQueue(ServiceBusConnectionString connectionString, string queuePath)
    {
        ServiceBusAdministrationClient client = GetManagementClient(connectionString);
        Response<QueueRuntimeProperties>? runtimeInfo = await client.GetQueueRuntimePropertiesAsync(queuePath);
        return new ServiceBusQueue(runtimeInfo.Value)
        {
            Name = runtimeInfo.Value.Name
        };
    }

    private Func<Task<DateTimeOffset>> CreateQueueCreationTimeReader(
        ServiceBusConnectionString connectionString,
        string queue)
    {
        ServiceBusAdministrationClient? client = null;
        return async () =>
        {
            client ??= GetManagementClient(connectionString);
            return (await client.GetQueueRuntimePropertiesAsync(queue)).Value.CreatedAt;
        };
    }

    private async Task<List<ServiceBusQueue>> GetQueues(ServiceBusAdministrationClient client)
    {
        var queueInfos = new List<QueueRuntimeProperties>();
        int numberOfPages = appSettings.QueueListFetchCount / MaxRequestItemsPerPage;
        int remainder = appSettings.QueueListFetchCount % (numberOfPages * MaxRequestItemsPerPage);

        AsyncPageable<QueueRuntimeProperties>? allQueues = client.GetQueuesRuntimePropertiesAsync();
        var count = 0;
        await foreach (QueueRuntimeProperties queue in allQueues)
        {
            queueInfos.Add(queue);
            count++;
            if (count >= appSettings.QueueListFetchCount)
                break;
        }

        return queueInfos.Select(q => new ServiceBusQueue(q)
            {
                Name = q.Name
            })
            .ToList();
    }
}
