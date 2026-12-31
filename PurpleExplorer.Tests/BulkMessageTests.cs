namespace PurpleExplorer.Tests;

public class BulkMessageTests
{
    [Fact]
    public async Task PurgeReadsCurrentBatchSizeForEachReceiveAndCountsAllPages()
    {
        var receiver = new TestReceiver();
        var batchSize = 0;

        long count = await BulkHelper.Purge(receiver, () => ++batchSize);

        Assert.Equal(3, count);
        Assert.Equal([1, 2, 3], receiver.BatchSizes);
        Assert.All(receiver.WaitTimes, wait => Assert.Equal(TimeSpan.FromSeconds(5), wait));
    }

    [Fact]
    public async Task TransferSendsEachPageAndReadsCurrentBatchSize()
    {
        var receiver = new TestReceiver();
        var sender = new TestSender();
        var batchSize = 0;

        long count = await BulkHelper.Transfer(receiver, sender, () => ++batchSize);

        Assert.Equal(3, count);
        Assert.Equal([1, 2, 3], receiver.BatchSizes);
        Assert.All(receiver.WaitTimes, wait => Assert.Equal(TimeSpan.FromSeconds(5), wait));
        Assert.Equal(["first", "second", "third"], sender.SentIds);
    }

    private sealed class BulkHelper : BaseHelper
    {
        public static Task<long> Purge(ServiceBusReceiver receiver, Func<int> getBatchSize) =>
            PurgeMessageBatches(receiver, getBatchSize);

        public static Task<long> Transfer(ServiceBusReceiver receiver, ServiceBusSender sender, Func<int> getBatchSize) =>
            TransferDlqMessageBatches(receiver, sender, getBatchSize);
    }

    private sealed class TestReceiver : ServiceBusReceiver
    {
        private readonly Queue<IReadOnlyList<ServiceBusReceivedMessage>> _pages = new([
            [ServiceBusModelFactory.ServiceBusReceivedMessage(messageId: "first")],
            [ServiceBusModelFactory.ServiceBusReceivedMessage(messageId: "second"),
             ServiceBusModelFactory.ServiceBusReceivedMessage(messageId: "third")],
            []
        ]);

        public List<int> BatchSizes { get; } = [];
        public List<TimeSpan?> WaitTimes { get; } = [];

        public override Task<IReadOnlyList<ServiceBusReceivedMessage>> ReceiveMessagesAsync(
            int maxMessages, TimeSpan? maxWaitTime = null, CancellationToken cancellationToken = default)
        {
            BatchSizes.Add(maxMessages);
            WaitTimes.Add(maxWaitTime);
            return Task.FromResult(_pages.Dequeue());
        }
    }

    private sealed class TestSender : ServiceBusSender
    {
        private List<ServiceBusMessage> _batchMessages = [];

        public List<string> SentIds { get; } = [];

        public override ValueTask<ServiceBusMessageBatch> CreateMessageBatchAsync(
            CancellationToken cancellationToken = default)
        {
            _batchMessages = [];
            return ValueTask.FromResult(ServiceBusModelFactory.ServiceBusMessageBatch(
                1024, _batchMessages, new CreateMessageBatchOptions(), _ => true));
        }

        public override Task SendMessagesAsync(ServiceBusMessageBatch batch, CancellationToken cancellationToken = default)
        {
            SentIds.AddRange(_batchMessages.Select(message => message.MessageId));
            return Task.CompletedTask;
        }
    }
}
