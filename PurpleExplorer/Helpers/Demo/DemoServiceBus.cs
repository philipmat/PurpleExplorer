using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using PurpleExplorer.Models;

namespace PurpleExplorer.Helpers.Demo;

/// <summary>
///     In-memory stand-in for Azure Service Bus. It serves every connection when the app is started with
///     <see cref="CommandLineSwitch" />, and otherwise only <see cref="DefaultConnectionString" />.
///     Every distinct connection string gets its own seeded namespace, so in demo mode the Connect dialog accepts any
///     text and several namespaces can be open side by side. Nothing is persisted; every run starts from the same data.
/// </summary>
public sealed partial class DemoServiceBus
{
    public const string CommandLineSwitch = "--demo";

    /// <summary>Entering this in the Connect dialog opens the demo namespace, with or without the switch.</summary>
    public const string DefaultConnectionString = "demo";

    // Short operations only flash the busy overlay; bulk operations keep it up long enough to see.
    public const int DefaultLatencyMilliseconds = 250;
    public const int BulkLatencyMilliseconds = 1200;

    private const string DefaultNamespaceName = "purple-demo";

    private readonly Dictionary<string, DemoNamespace> _namespaces = new(StringComparer.Ordinal);
    private readonly Lock _sync = new();

    public async Task<T> ExecuteAsync<T>(
        ServiceBusConnectionString connectionString,
        Func<DemoNamespace, T> operation,
        int latencyMilliseconds = DefaultLatencyMilliseconds)
    {
        await Task.Delay(Random.Shared.Next(latencyMilliseconds / 2, latencyMilliseconds));
        lock (_sync)
        {
            return operation(GetNamespace(connectionString));
        }
    }

    public Task ExecuteAsync(
        ServiceBusConnectionString connectionString,
        Action<DemoNamespace> operation,
        int latencyMilliseconds = DefaultLatencyMilliseconds) =>
        ExecuteAsync(
            connectionString,
            demoNamespace =>
            {
                operation(demoNamespace);
                return true;
            },
            latencyMilliseconds);

    public static bool IsDemoConnectionString(ServiceBusConnectionString connectionString) => string.Equals(
        connectionString.ConnectionString?.Trim(),
        DefaultConnectionString,
        StringComparison.OrdinalIgnoreCase);

    private DemoNamespace GetNamespace(ServiceBusConnectionString connectionString)
    {
        bool isDefault = IsDemoConnectionString(connectionString);
        string key = isDefault ? DefaultConnectionString : connectionString.ConnectionString?.Trim() ?? string.Empty;
        if (_namespaces.TryGetValue(key, out DemoNamespace? demoNamespace)) return demoNamespace;

        Match endpoint = EndpointHostRegex().Match(key);
        string name = isDefault ? DefaultNamespaceName
            : endpoint.Success ? endpoint.Groups[1].Value.ToLowerInvariant()
            : $"demo-{_namespaces.Count + 1}";
        demoNamespace = DemoDataGenerator.CreateNamespace(name);
        _namespaces[key] = demoNamespace;
        return demoNamespace;
    }

    [GeneratedRegex(@"sb://([^./:;]+)", RegexOptions.IgnoreCase)]
    private static partial Regex EndpointHostRegex();
}
