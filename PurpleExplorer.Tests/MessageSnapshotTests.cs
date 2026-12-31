using PurpleExplorer.Models;
using Xunit;

namespace PurpleExplorer.Tests;

public class MessageSnapshotTests
{
    [Theory]
    [InlineData(MessageRetrievalPolicy.EveryTime, 0, true)]
    [InlineData(MessageRetrievalPolicy.OncePerMinute, 59, false)]
    [InlineData(MessageRetrievalPolicy.OncePerMinute, 60, true)]
    [InlineData(MessageRetrievalPolicy.OnDemand, 3600, false)]
    public void RetrievalPolicyUsesLastSuccessfulFetch(MessageRetrievalPolicy policy, int seconds, bool fetch)
    {
        var snapshot = new MessageSnapshot();
        Assert.True(snapshot.ShouldFetch(policy, 100, MessageFetchOrder.Earliest, DateTimeOffset.Now));
        snapshot.Store([], false, 100, MessageFetchOrder.Earliest);
        var now = snapshot.UpdatedAt!.Value.AddSeconds(seconds);
        Assert.Equal(fetch, snapshot.ShouldFetch(policy, 100, MessageFetchOrder.Earliest, now));
        Assert.True(snapshot.ShouldFetch(policy, 100, MessageFetchOrder.MostRecent, now));
        Assert.True(snapshot.ShouldFetch(policy, 10, MessageFetchOrder.Earliest, now));
    }

    [Fact]
    public void EmptySuccessfulSnapshotIsReusableAndInvalidationIsIndependent()
    {
        var entity = new TestCollection();
        var active = entity.GetMessageSnapshot(false);
        var dlq = entity.GetMessageSnapshot(true);
        active.Store([], false, 100, MessageFetchOrder.Earliest);
        dlq.Store([], true, 100, MessageFetchOrder.Earliest);

        Assert.True(active.IsUsable(100, MessageFetchOrder.Earliest));
        Assert.True(dlq.IsUsable(10, MessageFetchOrder.MostRecent));
        entity.InvalidateMessages(false);
        Assert.False(active.IsUsable(100, MessageFetchOrder.Earliest));
        Assert.True(dlq.IsUsable(10, MessageFetchOrder.MostRecent));
    }

    [Fact]
    public void LimitedSnapshotDependsOnFetchSettingsAndOldRequestsCannotOverwrite()
    {
        var snapshot = new TestCollection().GetMessageSnapshot(false);
        int oldRequest = snapshot.BeginRequest();
        int newRequest = snapshot.BeginRequest();
        Assert.True(snapshot.TryStore(newRequest, [], false, 100, MessageFetchOrder.Earliest));
        Assert.False(snapshot.TryStore(oldRequest, [], true, 100, MessageFetchOrder.Earliest));
        Assert.False(snapshot.IsUsable(200, MessageFetchOrder.Earliest));
        Assert.False(snapshot.IsUsable(100, MessageFetchOrder.MostRecent));
    }

    [Fact]
    public void FailureRetainsSnapshotAndRequestsRetry()
    {
        var snapshot = new TestCollection().GetMessageSnapshot(false);
        snapshot.Store([], true, 100, MessageFetchOrder.Earliest);
        var updated = snapshot.UpdatedAt;
        snapshot.MarkFailed(snapshot.BeginRequest());
        Assert.Equal(updated, snapshot.UpdatedAt);
        Assert.True(snapshot.RetrieveAll);
        Assert.False(snapshot.IsUsable(100, MessageFetchOrder.Earliest));
        Assert.True(snapshot.TryStore(snapshot.BeginRequest(), [], true, 100, MessageFetchOrder.Earliest));
        Assert.True(snapshot.IsUsable(100, MessageFetchOrder.Earliest));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingRowAndClearRejectEarlierRequests(bool dlq)
    {
        var entity = new TestCollection();
        var snapshot = entity.GetMessageSnapshot(dlq);
        snapshot.Store([], false, 100, MessageFetchOrder.Earliest);
        int request = snapshot.BeginRequest();
        if (dlq) entity.RemoveDlqMessage(42); else entity.RemoveMessage(42);
        Assert.True(snapshot.IsUsable(100, MessageFetchOrder.Earliest));
        Assert.False(snapshot.TryStore(request, [], true, 100, MessageFetchOrder.Earliest));
        // The dropped results leave the list out of date.
        Assert.True(snapshot.Invalid);
        snapshot.Store([], false, 100, MessageFetchOrder.Earliest);
        request = snapshot.BeginRequest();
        if (dlq) entity.ClearDlqMessages(); else entity.ClearMessages();
        Assert.True(snapshot.IsUsable(100, MessageFetchOrder.Earliest));
        Assert.False(snapshot.TryStore(request, [], true, 100, MessageFetchOrder.Earliest));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ConfirmedRemovalOnlyRequiresBackfillForLimitedResults(bool dlq, bool retrieveAll)
    {
        var snapshot = new MessageSnapshot();
        var received = Azure.Messaging.ServiceBus.ServiceBusModelFactory.ServiceBusReceivedMessage(sequenceNumber: 42);
        snapshot.Store([new Message(received, dlq)], retrieveAll, 1, MessageFetchOrder.Earliest);
        int request = snapshot.BeginRequest();

        Assert.True(snapshot.Remove(42));

        Assert.Empty(snapshot.Messages);
        Assert.Equal(retrieveAll, snapshot.IsUsable(1, MessageFetchOrder.Earliest));
        Assert.False(snapshot.TryStore(request, [], true, 1, MessageFetchOrder.Earliest));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConfirmedRemovalLowersCountWhenMessageLeftTheLoadedPage(bool dlq)
    {
        var entity = new TestCollection { MessageCount = 5, DlqCount = 5 };
        var received = Azure.Messaging.ServiceBus.ServiceBusModelFactory.ServiceBusReceivedMessage(sequenceNumber: 42);

        entity.RemoveConfirmedMessage(new Message(received, dlq), entity.CreatedAt);

        Assert.Equal(dlq ? 5 : 4, entity.MessageCount);
        Assert.Equal(dlq ? 4 : 5, entity.DlqCount);
    }

    [Fact]
    public async Task SecondOperationOnTheSameEntityIsRejectedUntilTheFirstEnds()
    {
        var entity = new TestCollection();
        var pending = new TaskCompletionSource();
        Task first = entity.RunExclusive(() => pending.Task);

        await Assert.ThrowsAsync<InvalidOperationException>(() => entity.RunExclusive(() => Task.CompletedTask));
        pending.SetException(new TimeoutException());
        await Assert.ThrowsAsync<TimeoutException>(() => first);
        await entity.RunExclusive(() => Task.CompletedTask);
    }

    private sealed class TestCollection : MessageCollection;
}
