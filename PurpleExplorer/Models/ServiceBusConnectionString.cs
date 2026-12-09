namespace PurpleExplorer.Models;

public class ServiceBusConnectionString
{
    public bool UseManagedIdentity { get; set; }
    public string? ConnectionString { get; set; }

    [Newtonsoft.Json.JsonIgnore]
    public string EndpointDisplay => ConnectionString?.Split(';')
        .Select(part => part.Split('=', 2))
        .Where(parts => parts.Length == 2 && parts[0].Trim().Equals("Endpoint", StringComparison.OrdinalIgnoreCase))
        .Select(parts => parts[1].Trim())
        .FirstOrDefault() ?? "(Endpoint unavailable)";
}
