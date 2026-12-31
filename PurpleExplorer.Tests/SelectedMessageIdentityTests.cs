using PurpleExplorer.Helpers;
using PurpleExplorer.Helpers.Demo;
using PurpleExplorer.Models;
using Xunit;

namespace PurpleExplorer.Tests;

public class SelectedMessageIdentityTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectedOperationsRequireTheOriginalEntityEvenWhenIdentifiersMatch(bool subscription)
    {
        const string name = "selected-messages";
        const string topicName = "selected-topic";
        var connection = new ServiceBusConnectionString { ConnectionString = "demo" };
        var bus = new DemoServiceBus();
        var settings = new AppSettings();
        var queues = new DemoAwareQueueHelper(new QueueHelper(settings),
            new DemoQueueHelper(bus, settings));
        var topics = new DemoAwareTopicHelper(new TopicHelper(settings),
            new DemoTopicHelper(bus, settings));
        var entity = new DemoEntity(name, 42);
        var row = new DemoMessage { MessageId = "same-id", Body = BinaryData.FromString("original") };
        entity.Enqueue(row);
        entity.EnqueueDeadLetter(row, DateTimeOffset.UtcNow);
        await bus.ExecuteAsync(connection, ns =>
        {
            if (subscription)
            {
                var topic = new DemoTopic(topicName);
                topic.Subscriptions.Add(name, entity);
                ns.Topics.Add(topicName, topic);
            }
            else ns.Queues.Add(name, entity);
        }, 0);

        var active = entity.Peek(false, 1, MessageFetchOrder.Earliest).Single();
        var dlq = entity.Peek(true, 1, MessageFetchOrder.Earliest).Single();
        var confirmed = new List<long>();
        Task Delete(Message message, DateTimeOffset createdAt) => subscription
            ? topics.DeleteMessage(connection, topicName, name, message, message.IsDlq, createdAt)
            : queues.DeleteMessage(connection, name, message, message.IsDlq, createdAt);
        Task Purge(DateTimeOffset createdAt) => subscription
            ? topics.PurgeSelectedMessages(connection, topicName, name, false, [42], confirmed.Add, createdAt)
            : queues.PurgeSelectedMessages(connection, name, false, [42], confirmed.Add, createdAt);
        Task Resubmit(DateTimeOffset createdAt) => subscription
            ? topics.ResubmitDlqMessage(connection, topicName, name, dlq, createdAt, "edited")
            : queues.ResubmitDlqMessage(connection, name, dlq, createdAt, "edited");

        var stale = entity.CreatedAt.AddDays(-1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Delete(active, stale));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Delete(dlq, stale));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Purge(stale));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Resubmit(stale));
        Assert.Empty(confirmed);
        Assert.Equal(1, entity.ActiveMessageCount);
        Assert.Equal(1, entity.DeadLetterMessageCount);

        await Purge(entity.CreatedAt);
        Assert.Equal([42L], confirmed);
        await Resubmit(entity.CreatedAt);
        var copy = Assert.Single(entity.Peek(false, null, MessageFetchOrder.Earliest));
        Assert.Equal("edited", copy.Content);
        Assert.Equal(0, entity.DeadLetterMessageCount);
        await Delete(copy, entity.CreatedAt);
        Assert.Equal(0, entity.ActiveMessageCount);
    }
}
