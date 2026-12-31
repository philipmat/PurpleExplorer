namespace PurpleExplorer.Tests;

public class ServiceBusPathTests
{
    [Fact]
    public void QueueAndSubscriptionPathsMatchServiceBusConventions()
    {
        Assert.Equal("queue/$DeadLetterQueue", BaseHelper.GetDeadLetterPath("queue"));
        Assert.Equal("topic/Subscriptions/sub", TopicHelper.GetSubscriptionPath("topic", "sub"));
        Assert.Equal("topic/Subscriptions/sub/$DeadLetterQueue", TopicHelper.GetSubscriptionPath("topic", "sub", isDlq: true));
    }
}
