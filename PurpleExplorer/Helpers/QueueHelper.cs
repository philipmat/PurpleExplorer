using Azure;
using Message = PurpleExplorer.Models.Message;
using AzureMessage = Azure.Messaging.ServiceBus.ServiceBusMessage;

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
        bool retrieveAll = false)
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
            retrieveAll ? null : appSettings.QueueMessageFetchCount,
            appSettings.MessageFetchOrder,
            isDlq: false);
    }

    public async Task<IList<Message>> GetDlqMessages(
        ServiceBusConnectionString connectionString,
        string queueName,
        bool retrieveAll = false)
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
            retrieveAll ? null : appSettings.QueueMessageFetchCount,
            appSettings.MessageFetchOrder,
            isDlq: true);
    }

    public async Task DeadletterMessage(ServiceBusConnectionString connectionString, string queue, Message message)
    {
        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        ServiceBusReceiver? receiver = client.CreateReceiver(
            queue,
            new ServiceBusReceiverOptions
            {
                ReceiveMode = ServiceBusReceiveMode.PeekLock
            });

        while (true)
        {
            IReadOnlyList<ServiceBusReceivedMessage>? messages =
                await receiver.ReceiveMessagesAsync(appSettings.QueueMessageFetchCount);
            if (messages == null || messages.Count == 0) break;

            ServiceBusReceivedMessage? foundMessage =
                messages.FirstOrDefault(m => m.MessageId.Equals(message.MessageId));
            if (foundMessage != null)
            {
                await receiver.DeadLetterMessageAsync(foundMessage);
                break;
            }
        }
    }

    public async Task DeleteMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        bool isDlq)
    {
        string path = isDlq ? $"{queue}/$DeadLetterQueue" : queue;

        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        ServiceBusReceiver? receiver = client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions
            {
                ReceiveMode = ServiceBusReceiveMode.PeekLock
            });

        while (true)
        {
            IReadOnlyList<ServiceBusReceivedMessage>? messages =
                await receiver.ReceiveMessagesAsync(appSettings.QueueMessageFetchCount);
            if (messages == null || messages.Count == 0) break;

            ServiceBusReceivedMessage? foundMessage =
                messages.FirstOrDefault(m => m.SequenceNumber == message.SequenceNumber);
            if (foundMessage != null)
            {
                await receiver.CompleteMessageAsync(foundMessage);
                return;
            }
        }

        throw new InvalidOperationException(
            "The selected message could not be found. Refresh the messages and try again.");
    }

    public async Task ResubmitDlqMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        string? body = null)
    {
        var path = $"{queue}/$DeadLetterQueue";

        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.PeekLock });
        await using ServiceBusSender sender = client.CreateSender(queue);

        while (true)
        {
            IReadOnlyList<ServiceBusReceivedMessage> messages =
                await receiver.ReceiveMessagesAsync(appSettings.QueueMessageFetchCount);
            if (messages.Count == 0) break;

            ServiceBusReceivedMessage? foundMessage =
                messages.FirstOrDefault(m => m.SequenceNumber == message.SequenceNumber);
            if (foundMessage == null) continue;

            // The copy keeps all application properties except the broker-set DeadLetterReason and DeadLetterErrorDescription.
            var clonedMessage = new AzureMessage(foundMessage);
            if (body != null) clonedMessage.Body = BinaryData.FromString(body);
            var sent = false;
            try
            {
                await sender.SendMessageAsync(clonedMessage);
                sent = true;
                await receiver.CompleteMessageAsync(foundMessage);
            }
            catch (Exception ex) when (sent)
            {
                throw new InvalidOperationException(
                    "The message was sent back to the queue, but the original DLQ message could not be confirmed as removed. Refresh the DLQ before retrying to avoid sending a duplicate.",
                    ex);
            }

            return;
        }

        throw new InvalidOperationException(
            "The selected message could not be found. Refresh the messages and try again.");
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
        Action<long> onMessagePurged)
    {
        string path = isDlq ? $"{queue}/$DeadLetterQueue" : queue;
        return PurgeSelectedMessages(
            connectionString,
            path,
            appSettings.QueueMessageFetchCount,
            sequenceNumbers,
            onMessagePurged);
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
