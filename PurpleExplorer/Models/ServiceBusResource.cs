namespace PurpleExplorer.Models;

public class ServiceBusResource
{
    private readonly ServiceBusEntityGroup _queueGroup;
    private readonly ServiceBusEntityGroup _topicGroup;

    public ServiceBusResource()
    {
        _queueGroup = new ServiceBusEntityGroup(this, "Queues", Queues);
        _topicGroup = new ServiceBusEntityGroup(this, "Topics", Topics);
        EntityGroups = [_queueGroup, _topicGroup];
    }

    public string? Name { get; set; }
    public DateTimeOffset CreatedTime { get; init; }
    public ServiceBusConnectionString? ConnectionString { get; init; }
    public ObservableCollection<ServiceBusQueue> Queues { get; } = [];
    public ObservableCollection<ServiceBusTopic> Topics { get; } = [];
    public IReadOnlyList<ServiceBusEntityGroup> EntityGroups { get; }

    public void AddTopics(params ServiceBusTopic[] topics)
    {
        foreach (ServiceBusTopic topic in topics)
        {
            topic.ServiceBus = this;
            Topics.Add(topic);
        }
    }

    public void AddQueues(params ServiceBusQueue[] queues)
    {
        foreach (ServiceBusQueue queue in queues)
        {
            queue.ServiceBus = this;
            Queues.Add(queue);
        }
    }

    public override bool Equals(object? obj)
    {
        var comparingResource = obj as ServiceBusResource;
        return comparingResource != null && string.Equals(Name, comparingResource.Name) &&
               CreatedTime.Equals(comparingResource.CreatedTime) &&
               ReferenceEquals(ConnectionString, comparingResource.ConnectionString);
    }

    public override int GetHashCode() => HashCode.Combine(Name, CreatedTime, ConnectionString);

    internal void UpdateEntityCounts(int queueCount, int topicCount)
    {
        _queueGroup.TotalCount = queueCount;
        _topicGroup.TotalCount = topicCount;
    }
}
