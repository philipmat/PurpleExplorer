using Azure.Messaging.ServiceBus;
using PurpleExplorer.Helpers;
using PurpleExplorer.Helpers.Demo;
using PurpleExplorer.Models;
using Xunit;

namespace PurpleExplorer.Tests;

public class DeadLetterSettlementTests
{
    private static readonly DateTimeOffset EntityCreatedAt = DateTimeOffset.UnixEpoch;

    [Fact]
    public async Task AzureScanSettlesSelectedSequenceAndWaitsForConfirmation()
    {
        var settlement = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var receiver = new TestReceiver([CreateReceivedMessage(1), CreateReceivedMessage(2)], settlement.Task);

        Task move = AzureScanner.DeadLetter(receiver, 2);

        Assert.Equal(2, receiver.SettlementCandidate?.SequenceNumber);
        Assert.False(move.IsCompleted);
        settlement.SetResult();
        await move;
    }

    [Fact]
    public async Task AzureScanReportsMissingSequence()
    {
        var receiver = new TestReceiver([CreateReceivedMessage(1)], Task.CompletedTask);

        await Assert.ThrowsAsync<InvalidOperationException>(() => AzureScanner.DeadLetter(receiver, 2));

        Assert.Null(receiver.SettlementCandidate);
    }

    [Fact]
    public async Task AzureScanPropagatesSettlementFailure()
    {
        var failure = new ServiceBusException("Message lock lost.", ServiceBusFailureReason.MessageLockLost);
        var receiver = new TestReceiver([CreateReceivedMessage(2)], Task.FromException(failure));

        Assert.Same(failure, await Assert.ThrowsAsync<ServiceBusException>(() => AzureScanner.DeadLetter(receiver, 2)));
    }

    [Fact]
    public async Task AzureScanRejectsAnAlreadyReplacedEntityBeforeReceiving()
    {
        var receiver = new TestReceiver([CreateReceivedMessage(2)], Task.CompletedTask);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => AzureScanner.DeadLetter(receiver, 2, () => Task.FromResult(EntityCreatedAt.AddSeconds(1))));

        Assert.Equal(0, receiver.ReceiveCount);
        Assert.Null(receiver.SettlementCandidate);
    }

    [Fact]
    public async Task AzureScanRejectsAnEntityReplacedDuringTheScan()
    {
        var receiver = new TestReceiver([CreateReceivedMessage(2)], Task.CompletedTask);
        var creationTimes = new Queue<DateTimeOffset>([EntityCreatedAt, EntityCreatedAt.AddSeconds(1)]);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => AzureScanner.DeadLetter(receiver, 2, () => Task.FromResult(creationTimes.Dequeue())));

        Assert.Equal(1, receiver.ReceiveCount);
        Assert.Null(receiver.SettlementCandidate);
    }

    [Fact]
    public void DemoMovesOnlyTheSelectedSequenceAndReportsAMiss()
    {
        var entity = new DemoEntity("messages", 1);
        entity.Enqueue(new DemoMessage { Body = BinaryData.FromString("first"), MessageId = "duplicate" });
        entity.Enqueue(new DemoMessage { Body = BinaryData.FromString("second"), MessageId = "duplicate" });

        entity.DeadLetter(2, entity.CreatedAt);
        Assert.Throws<InvalidOperationException>(() => entity.DeadLetter(2, entity.CreatedAt));

        Assert.Equal(1, Assert.Single(entity.Peek(false, null, MessageFetchOrder.MostRecent)).SequenceNumber);
        Assert.Equal(2, Assert.Single(entity.Peek(true, null, MessageFetchOrder.MostRecent)).SequenceNumber);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DemoHelperRejectsReplacementWithReusedSequence(bool isSubscription)
    {
        const string entityName = "test-messages";
        const string topicName = "test-topic";
        var connection = new ServiceBusConnectionString { ConnectionString = "demo" };
        var serviceBus = new DemoServiceBus();
        var settings = new AppSettings();
        var replacement = new DemoEntity(entityName, 2) { CreatedAt = EntityCreatedAt.AddSeconds(1) };
        replacement.Enqueue(new DemoMessage { Body = BinaryData.FromString("replacement"), MessageId = "duplicate" });
        await serviceBus.ExecuteAsync(connection, demoNamespace =>
        {
            if (isSubscription)
            {
                var topic = new DemoTopic(topicName);
                topic.Subscriptions.Add(entityName, replacement);
                demoNamespace.Topics.Add(topicName, topic);
            }
            else
                demoNamespace.Queues.Add(entityName, replacement);
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => isSubscription
            ? new DemoTopicHelper(serviceBus, settings).DeadLetterMessage(connection, topicName, entityName, 2, EntityCreatedAt)
            : new DemoQueueHelper(serviceBus, settings).DeadLetterMessage(connection, entityName, 2, EntityCreatedAt));

        Assert.Equal(1, replacement.ActiveMessageCount);
        Assert.Equal(0, replacement.DeadLetterMessageCount);
    }

    private static ServiceBusReceivedMessage CreateReceivedMessage(long sequenceNumber) =>
        ServiceBusModelFactory.ServiceBusReceivedMessage(messageId: "duplicate", sequenceNumber: sequenceNumber);

    private sealed class AzureScanner : BaseHelper
    {
        public static Task DeadLetter(
            ServiceBusReceiver receiver,
            long sequenceNumber,
            Func<Task<DateTimeOffset>>? getCurrentCreatedAt = null) =>
            DeadLetterBySequenceNumber(
                receiver,
                1,
                sequenceNumber,
                EntityCreatedAt,
                getCurrentCreatedAt ?? (() => Task.FromResult(EntityCreatedAt)));
    }

    private sealed class TestReceiver(IEnumerable<ServiceBusReceivedMessage> messages, Task settlement) : ServiceBusReceiver
    {
        private readonly Queue<ServiceBusReceivedMessage> _messages = new(messages);

        public ServiceBusReceivedMessage? SettlementCandidate { get; private set; }
        public int ReceiveCount { get; private set; }

        public override Task<IReadOnlyList<ServiceBusReceivedMessage>> ReceiveMessagesAsync(
            int maxMessages,
            TimeSpan? maxWaitTime = null,
            CancellationToken cancellationToken = default)
        {
            ReceiveCount++;
            return Task.FromResult<IReadOnlyList<ServiceBusReceivedMessage>>(
                _messages.TryDequeue(out var message) ? [message] : []);
        }

        public override Task DeadLetterMessageAsync(
            ServiceBusReceivedMessage message,
            IDictionary<string, object>? propertiesToModify = null,
            CancellationToken cancellationToken = default)
        {
            SettlementCandidate = message;
            return settlement;
        }
    }
}
