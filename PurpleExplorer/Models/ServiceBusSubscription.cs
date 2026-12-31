namespace PurpleExplorer.Models;

public class ServiceBusSubscription(SubscriptionRuntimeProperties subscription) : MessageCollection(
    subscription.ActiveMessageCount,
    subscription.DeadLetterMessageCount,
    subscription.CreatedAt)
{
    public string Name { get; set; } = subscription.SubscriptionName;

    public ServiceBusTopic? Topic { get; set; }
}
