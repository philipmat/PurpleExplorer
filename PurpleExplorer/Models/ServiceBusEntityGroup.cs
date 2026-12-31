using System.Collections;

namespace PurpleExplorer.Models;

public class ServiceBusEntityGroup(
    ServiceBusResource serviceBus,
    string name,
    IEnumerable entries) : ReactiveObject
{
    public ServiceBusResource ServiceBus { get; } = serviceBus;
    public string Name { get; } = name;
    public IEnumerable Entries { get; } = entries;

    public int TotalCount
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}
