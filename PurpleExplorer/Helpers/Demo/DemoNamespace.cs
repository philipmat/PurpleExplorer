using System;
using System.Collections.Generic;
using Azure.Messaging.ServiceBus;

namespace PurpleExplorer.Helpers.Demo;

public sealed class DemoNamespace(string name, DateTimeOffset createdTime)
{
    public string Name { get; } = name;
    public DateTimeOffset CreatedTime { get; } = createdTime;

    // Service Bus entity names are case-insensitive and are listed in alphabetical order.
    public SortedDictionary<string, DemoTopic> Topics { get; } = new(StringComparer.OrdinalIgnoreCase);
    public SortedDictionary<string, DemoEntity> Queues { get; } = new(StringComparer.OrdinalIgnoreCase);

    public DemoTopic GetTopic(string topicName) =>
        Topics.TryGetValue(topicName, out DemoTopic? topic) ? topic : throw NotFound($"Topic '{topicName}'");

    public DemoEntity GetSubscription(string topicName, string subscriptionName) =>
        GetTopic(topicName).Subscriptions.TryGetValue(subscriptionName, out DemoEntity? subscription)
            ? subscription
            : throw NotFound($"Subscription '{topicName}/{subscriptionName}'");

    public DemoEntity GetQueue(string queueName) =>
        Queues.TryGetValue(queueName, out DemoEntity? queue) ? queue : throw NotFound($"Queue '{queueName}'");

    public void CreateSubscription(string topicName, string subscriptionName)
    {
        DemoTopic topic = GetTopic(topicName);
        if (!topic.Subscriptions.TryAdd(subscriptionName, new DemoEntity(subscriptionName, 1)))
        {
            throw new ServiceBusException(
                $"Subscription '{topicName}/{subscriptionName}' already exists.",
                ServiceBusFailureReason.MessagingEntityAlreadyExists);
        }
    }

    public void DeleteSubscription(string topicName, string subscriptionName)
    {
        if (!GetTopic(topicName).Subscriptions.Remove(subscriptionName))
            throw NotFound($"Subscription '{topicName}/{subscriptionName}'");
    }

    /// <summary>Sends to a topic or a queue, like a <see cref="ServiceBusSender" /> created for the path.</summary>
    public void Send(string entityPath, DemoMessage message)
    {
        if (Queues.TryGetValue(entityPath, out DemoEntity? queue))
        {
            queue.Enqueue(message);
            return;
        }

        // A topic delivers a copy to every subscription; the demo has no subscription filters.
        foreach (DemoEntity subscription in GetTopic(entityPath).Subscriptions.Values)
            subscription.Enqueue(message);
    }

    private static ServiceBusException NotFound(string entity) =>
        new($"{entity} could not be found.", ServiceBusFailureReason.MessagingEntityNotFound);
}
