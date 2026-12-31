using Azure.Identity;

namespace PurpleExplorer.Helpers;

public abstract class BaseHelper
{
    protected const int MaxRequestItemsPerPage = 100;

    protected ServiceBusAdministrationClient GetManagementClient(ServiceBusConnectionString connectionString)
    {
        string managementConnectionString = NormalizeConnectionString(connectionString.ConnectionString, "5300");

        if (connectionString.UseManagedIdentity)
            return new ServiceBusAdministrationClient(managementConnectionString, new DefaultAzureCredential());

        return new ServiceBusAdministrationClient(managementConnectionString);
    }

    protected ServiceBusReceiver GetMessageReceiver(
        ServiceBusConnectionString connectionString,
        string path,
        ServiceBusReceiveMode receiveMode)
    {
        ServiceBusClient client = GetServiceBusClient(connectionString);
        return client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions
            {
                ReceiveMode = receiveMode
            });
    }

    protected ServiceBusSender GetTopicClient(ServiceBusConnectionString connectionString, string path)
    {
        ServiceBusClient client = GetServiceBusClient(connectionString);
        return client.CreateSender(path);
    }

    protected ServiceBusSender GetQueueClient(ServiceBusConnectionString connectionString, string queueName)
    {
        ServiceBusClient client = GetServiceBusClient(connectionString);
        return client.CreateSender(queueName);
    }

    protected ServiceBusClient GetServiceBusClient(ServiceBusConnectionString connectionString)
    {
        string messagingConnectionString = NormalizeConnectionString(connectionString.ConnectionString, "5672");

        if (connectionString.UseManagedIdentity)
            return new ServiceBusClient(messagingConnectionString, new DefaultAzureCredential());

        return new ServiceBusClient(messagingConnectionString);
    }

    protected static async Task<IList<Message>> PeekMessages(
        ServiceBusReceiver receiver,
        int? maxCount,
        MessageFetchOrder order,
        bool isDlq)
    {
        if (maxCount <= 0) return [];
        if (maxCount is int earliestCount && order != MessageFetchOrder.MostRecent)
            return await PeekEarliestMessages(receiver, earliestCount, isDlq);

        var allMessages = new List<ServiceBusReceivedMessage>();
        var newest = new PriorityQueue<ServiceBusReceivedMessage, (DateTimeOffset, long)>();
        while (true)
        {
            // Repeated calls on the same receiver continue its browse. A short page can still have successors.
            IReadOnlyList<ServiceBusReceivedMessage> page = await receiver.PeekMessagesAsync(MaxRequestItemsPerPage);
            if (page.Count == 0) break;

            if (maxCount is not int limit)
            {
                allMessages.AddRange(page);
                continue;
            }

            foreach (ServiceBusReceivedMessage message in page)
            {
                var priority = (message.EnqueuedTime, message.SequenceNumber);
                if (newest.Count < limit)
                    newest.Enqueue(message, priority);
                else
                    newest.EnqueueDequeue(message, priority);
            }
        }

        IEnumerable<ServiceBusReceivedMessage> messages = maxCount.HasValue
            ? newest.UnorderedItems.Select(item => item.Element)
            : allMessages;
        return messages.OrderByDescending(message => message.EnqueuedTime)
            .ThenByDescending(message => message.SequenceNumber)
            .Select(message => new Message(message, isDlq))
            .ToList();
    }

    protected static async Task DeadLetterBySequenceNumber(
        ServiceBusReceiver receiver,
        int batchSize,
        long sequenceNumber,
        DateTimeOffset expectedCreatedAt,
        Func<Task<DateTimeOffset>> getCurrentCreatedAt)
    {
        ServiceBusReceivedMessage message = await FindSelectedMessage(
            receiver, batchSize, sequenceNumber, expectedCreatedAt, getCurrentCreatedAt);
        await receiver.DeadLetterMessageAsync(message);
    }

    protected static async Task DeleteBySequenceNumber(
        ServiceBusReceiver receiver,
        int batchSize,
        long sequenceNumber,
        DateTimeOffset expectedCreatedAt,
        Func<Task<DateTimeOffset>> getCurrentCreatedAt)
    {
        ServiceBusReceivedMessage message = await FindSelectedMessage(
            receiver, batchSize, sequenceNumber, expectedCreatedAt, getCurrentCreatedAt);
        await receiver.CompleteMessageAsync(message);
    }

    protected static async Task ResubmitBySequenceNumber(
        ServiceBusReceiver receiver,
        ServiceBusSender sender,
        int batchSize,
        long sequenceNumber,
        DateTimeOffset expectedCreatedAt,
        Func<Task<DateTimeOffset>> getCurrentCreatedAt,
        string destinationKind,
        string? body)
    {
        ServiceBusReceivedMessage message = await FindSelectedMessage(
            receiver, batchSize, sequenceNumber, expectedCreatedAt, getCurrentCreatedAt);

        // The copy keeps application properties except the broker-set dead-letter reason and description.
        var clone = new ServiceBusMessage(message);
        if (body != null) clone.Body = BinaryData.FromString(body);
        await sender.SendMessageAsync(clone);
        try
        {
            EnsureEntityCreationTime(expectedCreatedAt, await getCurrentCreatedAt());
            await receiver.CompleteMessageAsync(message);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"The message was sent back to the {destinationKind}, but the original DLQ message could not be confirmed as removed. Refresh the DLQ before retrying to avoid sending a duplicate.",
                ex);
        }
    }

    protected static async Task<long> PurgeMessageBatches(ServiceBusReceiver receiver, Func<int> getBatchSize)
    {
        long purgedCount = 0;
        TimeSpan operationTimeout = TimeSpan.FromSeconds(5);
        while (true)
        {
            IReadOnlyList<ServiceBusReceivedMessage>? messages = await receiver.ReceiveMessagesAsync(
                getBatchSize(), operationTimeout);
            if (messages == null || messages.Count == 0) break;
            purgedCount += messages.Count;
        }

        return purgedCount;
    }

    protected static async Task<long> TransferDlqMessageBatches(
        ServiceBusReceiver receiver,
        ServiceBusSender sender,
        Func<int> getBatchSize)
    {
        long transferredCount = 0;
        TimeSpan operationTimeout = TimeSpan.FromSeconds(5);
        while (true)
        {
            IReadOnlyList<ServiceBusReceivedMessage>? messages = await receiver.ReceiveMessagesAsync(
                getBatchSize(), operationTimeout);
            if (messages == null || messages.Count == 0) break;

            IEnumerable<ServiceBusMessage> messagesToSend = messages.Select(m => new ServiceBusMessage(m));
            transferredCount += await SendMessagesInBatches(sender, messagesToSend);
        }

        return transferredCount;
    }

    protected async Task PurgeSelectedMessages(
        ServiceBusConnectionString connectionString,
        string path,
        int batchSize,
        IEnumerable<long> sequenceNumbers,
        Action<long> onMessagePurged,
        DateTimeOffset expectedCreatedAt,
        Func<Task<DateTimeOffset>> getCurrentCreatedAt)
    {
        var remaining = new HashSet<long>(sequenceNumbers);
        if (remaining.Count == 0) return;

        await using ServiceBusClient client = GetServiceBusClient(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(
            path,
            new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.PeekLock });

        await PurgeSelectedBySequenceNumbers(
            receiver, batchSize, remaining, onMessagePurged, expectedCreatedAt, getCurrentCreatedAt);
    }

    protected static async Task PurgeSelectedBySequenceNumbers(
        ServiceBusReceiver receiver,
        int batchSize,
        HashSet<long> remaining,
        Action<long> onMessagePurged,
        DateTimeOffset expectedCreatedAt,
        Func<Task<DateTimeOffset>> getCurrentCreatedAt)
    {
        EnsureEntityCreationTime(expectedCreatedAt, await getCurrentCreatedAt());

        while (remaining.Count > 0)
        {
            IReadOnlyList<ServiceBusReceivedMessage> messages =
                await receiver.ReceiveMessagesAsync(batchSize, TimeSpan.FromSeconds(5));
            if (messages.Count == 0) break;

            // Abandoning the nonmatching messages here could redeliver them during the scan.
            ServiceBusReceivedMessage[] matches =
                messages.Where(message => remaining.Contains(message.SequenceNumber)).ToArray();
            if (matches.Length == 0) continue;

            // Once per batch: a lookup per message could outlast the batch's locks. Locks taken from an entity
            // replaced after this check cannot complete messages in its replacement.
            EnsureEntityCreationTime(expectedCreatedAt, await getCurrentCreatedAt());
            foreach (ServiceBusReceivedMessage message in matches)
            {
                await receiver.CompleteMessageAsync(message);
                remaining.Remove(message.SequenceNumber);
                onMessagePurged(message.SequenceNumber);
            }
        }
    }

    /// <summary>
    /// Sends messages in size-safe batches. The Service Bus SDK rejects a single send whose combined
    /// payload exceeds the entity's maximum message size (e.g. 262144 bytes on the Standard tier), so we
    /// pack messages into <see cref="ServiceBusMessageBatch"/> instances and flush each one as it fills.
    /// Returns the number of messages that were actually sent.
    /// </summary>
    protected static async Task<int> SendMessagesInBatches(
        ServiceBusSender sender,
        IEnumerable<ServiceBusMessage> messages)
    {
        var sentCount = 0;
        ServiceBusMessageBatch batch = await sender.CreateMessageBatchAsync();
        try
        {
            foreach (ServiceBusMessage message in messages)
            {
                if (batch.TryAddMessage(message)) continue;

                // The message did not fit. Flush the current batch (if any) and start a fresh one.
                if (batch.Count > 0)
                {
                    await sender.SendMessagesAsync(batch);
                    sentCount += batch.Count;
                    batch.Dispose();
                    batch = await sender.CreateMessageBatchAsync();
                }

                // Retry against the now-empty batch. If it still does not fit, this single message
                // exceeds the entity's maximum message size and cannot be transferred.
                if (!batch.TryAddMessage(message))
                    throw new ServiceBusException(
                        $"Message '{message.MessageId}' is too large to fit in a single batch and cannot be transferred.",
                        ServiceBusFailureReason.MessageSizeExceeded);
            }

            if (batch.Count > 0)
            {
                await sender.SendMessagesAsync(batch);
                sentCount += batch.Count;
            }
        }
        finally
        {
            batch.Dispose();
        }

        return sentCount;
    }

    internal static string GetDeadLetterPath(string entityPath) => $"{entityPath}/$DeadLetterQueue";

    internal static string NormalizeConnectionString(string? connectionString, string port)
    {
        if (string.IsNullOrEmpty(connectionString))
            return string.Empty;

        return connectionString.Contains("UseDevelopmentEmulator=true", StringComparison.OrdinalIgnoreCase)
            ? EnsurePort(connectionString, port)
            : connectionString;
    }

    internal static void EnsureEntityCreationTime(DateTimeOffset expectedCreatedAt, DateTimeOffset currentCreatedAt)
    {
        if (expectedCreatedAt == default || expectedCreatedAt != currentCreatedAt)
            throw new InvalidOperationException(
                "The selected queue or subscription could not be verified. Refresh the messages and try again.");
    }

    private static async Task<ServiceBusReceivedMessage> FindSelectedMessage(
        ServiceBusReceiver receiver,
        int batchSize,
        long sequenceNumber,
        DateTimeOffset expectedCreatedAt,
        Func<Task<DateTimeOffset>> getCurrentCreatedAt)
    {
        EnsureEntityCreationTime(expectedCreatedAt, await getCurrentCreatedAt());

        while (true)
        {
            IReadOnlyList<ServiceBusReceivedMessage> messages = await receiver.ReceiveMessagesAsync(batchSize);
            if (messages.Count == 0) break;

            ServiceBusReceivedMessage? match = messages.FirstOrDefault(message => message.SequenceNumber == sequenceNumber);
            if (match == null) continue;

            // A same-name replacement may have reused the sequence number during the receive scan.
            EnsureEntityCreationTime(expectedCreatedAt, await getCurrentCreatedAt());
            return match;
        }

        throw new InvalidOperationException(
            "The selected message could not be found. Refresh the messages and try again.");
    }

    private static async Task<IList<Message>> PeekEarliestMessages(
        ServiceBusReceiver receiver,
        int maxCount,
        bool isDlq)
    {
        var messages = new List<Message>();
        while (messages.Count < maxCount)
        {
            int pageSize = Math.Min(MaxRequestItemsPerPage, maxCount - messages.Count);
            IReadOnlyList<ServiceBusReceivedMessage> page = await receiver.PeekMessagesAsync(pageSize);
            if (page.Count == 0) break;

            messages.AddRange(page.Select(message => new Message(message, isDlq)));
        }

        return messages;
    }

    private static string EnsurePort(string connectionString, string port)
    {
        // Parse the connection string to modify the Endpoint
        string[] parts = connectionString.Split(';');
        for (var i = 0; i < parts.Length; i++)
            if (parts[i].StartsWith("Endpoint=", StringComparison.OrdinalIgnoreCase))
            {
                string endpoint = parts[i].Substring("Endpoint=".Length);

                // Remove any existing port
                if (endpoint.Contains(":"))
                {
                    string[] uriParts = endpoint.Split(':');
                    if (uriParts.Length >= 2)
                        // Reconstruct without port: sb://hostname
                        endpoint = $"{uriParts[0]}:{uriParts[1]}";
                }

                // Add the specified port
                parts[i] = $"Endpoint={endpoint}:{port}";
                break;
            }

        return string.Join(";", parts);
    }
}
