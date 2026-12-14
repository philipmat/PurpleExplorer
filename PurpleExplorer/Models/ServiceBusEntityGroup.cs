using System.Collections;

namespace PurpleExplorer.Models;

public class ServiceBusEntityGroup(
    ServiceBusResource serviceBus,
    string name,
    IEnumerable entries) : ReactiveObject
{
    private int _totalCount;

    public ServiceBusResource ServiceBus { get; } = serviceBus;
    public string Name { get; } = name;
    public IEnumerable Entries { get; } = entries;

    public int TotalCount
    {
        get => _totalCount;
        set => this.RaiseAndSetIfChanged(ref _totalCount, value);
    }
}
