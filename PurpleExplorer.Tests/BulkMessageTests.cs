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

    private sealed class BulkHelper : BaseHelper
    {
        public static Task<long> Purge(ServiceBusReceiver receiver, Func<int> getBatchSize) =>
            PurgeMessages(receiver, getBatchSize);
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
}
