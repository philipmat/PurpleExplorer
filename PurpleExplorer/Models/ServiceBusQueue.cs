namespace PurpleExplorer.Models;

public class ServiceBusQueue(QueueRuntimeProperties runtimeInfo) : MessageCollection(
    runtimeInfo.ActiveMessageCount,
    runtimeInfo.DeadLetterMessageCount,
    runtimeInfo.CreatedAt)
{
    public string Name { get; set; } = runtimeInfo.Name;
    public ServiceBusResource? ServiceBus { get; set; }
}
