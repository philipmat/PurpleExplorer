using Azure.Messaging.ServiceBus;
using PurpleExplorer.Helpers;
using Xunit;

namespace PurpleExplorer.Tests;

public class AzureSelectedMessageMutationTests
{
    private static readonly DateTimeOffset OriginalCreationTime = DateTimeOffset.UnixEpoch;
    private static readonly DateTimeOffset ReplacementCreationTime = OriginalCreationTime.AddMinutes(1);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteRejectsReplacementWithReusedSequence(bool replacedBeforeScan)
    {
        var receiver = new TestReceiver(10);
        Func<Task<DateTimeOffset>> readCreationTime = replacedBeforeScan
            ? ReadCreationTimes(ReplacementCreationTime)
            : ReadCreationTimes(OriginalCreationTime, ReplacementCreationTime);

        await Assert.ThrowsAsync<InvalidOperationException>(() => MutationHelper.Delete(receiver, readCreationTime));

        Assert.Equal(replacedBeforeScan ? 0 : 1, receiver.ReceiveCount);
        Assert.Empty(receiver.CompletedSequences);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ResubmitRejectsReplacementBeforeSending(bool replacedBeforeScan)
    {
        var receiver = new TestReceiver(10);
        var sender = new TestSender();
        Func<Task<DateTimeOffset>> readCreationTime = replacedBeforeScan
            ? ReadCreationTimes(ReplacementCreationTime)
            : ReadCreationTimes(OriginalCreationTime, ReplacementCreationTime);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => MutationHelper.Resubmit(receiver, sender, readCreationTime));

        Assert.Equal(replacedBeforeScan ? 0 : 1, receiver.ReceiveCount);
        Assert.Equal(0, sender.SendCount);
        Assert.Empty(receiver.CompletedSequences);
    }

    [Fact]
    public async Task ResubmitReportsConfirmedSendWhenSourceIsReplacedBeforeCompletion()
    {
        var receiver = new TestReceiver(10);
        var sender = new TestSender();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => MutationHelper.Resubmit(
            receiver,
            sender,
            ReadCreationTimes(OriginalCreationTime, OriginalCreationTime, ReplacementCreationTime)));

        Assert.Contains("The message was sent back to the queue", error.Message);
        Assert.Equal(1, sender.SendCount);
        Assert.Empty(receiver.CompletedSequences);
    }

    [Fact]
    public async Task DeleteStopsWhenCreationTimeCannotBeVerified()
    {
        var receiver = new TestReceiver(10);
        var failure = new TimeoutException("Runtime lookup failed");

        await Assert.ThrowsAsync<TimeoutException>(() =>
            MutationHelper.Delete(receiver, () => Task.FromException<DateTimeOffset>(failure)));

        Assert.Equal(0, receiver.ReceiveCount);
        Assert.Empty(receiver.CompletedSequences);
    }

    [Fact]
    public async Task PurgeRejectsReplacementBeforeReceiving()
    {
        var receiver = new TestReceiver(10, 20);
        var reported = new List<long>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => MutationHelper.Purge(
            receiver, reported.Add, ReadCreationTimes(ReplacementCreationTime)));

        Assert.Equal(0, receiver.ReceiveCount);
        Assert.Empty(receiver.CompletedSequences);
        Assert.Empty(reported);
    }

    [Fact]
    public async Task PurgeRechecksReceivedBatchBeforeCompletingAnyMatch()
    {
        var receiver = new TestReceiver(10, 20);
        var reported = new List<long>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => MutationHelper.Purge(
            receiver,
            reported.Add,
            ReadCreationTimes(OriginalCreationTime, ReplacementCreationTime)));

        Assert.Equal(1, receiver.ReceiveCount);
        Assert.Empty(receiver.CompletedSequences);
        Assert.Empty(reported);
    }

    [Fact]
    public async Task PurgeLooksUpCreationTimeOncePerBatch()
    {
        var receiver = new TestReceiver(10, 20);
        var reported = new List<long>();

        // A third lookup would find the queue empty and throw.
        await MutationHelper.Purge(
            receiver, reported.Add, ReadCreationTimes(OriginalCreationTime, OriginalCreationTime));

        Assert.Equal([10, 20], receiver.CompletedSequences);
        Assert.Equal([10, 20], reported);
    }

    private static Func<Task<DateTimeOffset>> ReadCreationTimes(params DateTimeOffset[] results)
    {
        var times = new Queue<DateTimeOffset>(results);
        return () => Task.FromResult(times.Dequeue());
    }

    private sealed class MutationHelper : BaseHelper
    {
        public static Task Delete(ServiceBusReceiver receiver, Func<Task<DateTimeOffset>> readCreationTime) =>
            DeleteBySequenceNumber(receiver, 1, 10, OriginalCreationTime, readCreationTime);

        public static Task Resubmit(
            ServiceBusReceiver receiver,
            ServiceBusSender sender,
            Func<Task<DateTimeOffset>> readCreationTime) =>
            ResubmitBySequenceNumber(receiver, sender, 1, 10, OriginalCreationTime, readCreationTime, "queue", null);

        public static Task Purge(
            ServiceBusReceiver receiver,
            Action<long> reportCompletion,
            Func<Task<DateTimeOffset>> readCreationTime) =>
            PurgeSelectedBySequenceNumbers(receiver, 2, [10, 20], reportCompletion, OriginalCreationTime, readCreationTime);
    }

    private sealed class TestReceiver(params long[] sequenceNumbers) : ServiceBusReceiver
    {
        private readonly IReadOnlyList<ServiceBusReceivedMessage> _messages = sequenceNumbers.Select(sequenceNumber =>
            ServiceBusModelFactory.ServiceBusReceivedMessage(body: BinaryData.FromString("body"), sequenceNumber: sequenceNumber))
            .ToList();

        public int ReceiveCount { get; private set; }
        public List<long> CompletedSequences { get; } = [];

        public override Task<IReadOnlyList<ServiceBusReceivedMessage>> ReceiveMessagesAsync(
            int maxMessages,
            TimeSpan? maxWaitTime = null,
            CancellationToken cancellationToken = default)
        {
            ReceiveCount++;
            return Task.FromResult(ReceiveCount == 1 ? _messages : []);
        }

        public override Task CompleteMessageAsync(
            ServiceBusReceivedMessage message,
            CancellationToken cancellationToken = default)
        {
            CompletedSequences.Add(message.SequenceNumber);
            return Task.CompletedTask;
        }
    }

    private sealed class TestSender : ServiceBusSender
    {
        public int SendCount { get; private set; }

        public override Task SendMessageAsync(ServiceBusMessage message, CancellationToken cancellationToken = default)
        {
            SendCount++;
            return Task.CompletedTask;
        }
    }
}
