using System;
using System.Collections.Generic;

namespace PurpleExplorer.Helpers.Demo;

public sealed class DemoTopic(string name)
{
    public string Name { get; } = name;
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    // Service Bus entity names are case-insensitive and are listed in alphabetical order.
    public SortedDictionary<string, DemoEntity> Subscriptions { get; } = new(StringComparer.OrdinalIgnoreCase);
}
