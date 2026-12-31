using Newtonsoft.Json;

namespace PurpleExplorer.Models;

public sealed record MessageColumn(string Id, bool IsVisible = true)
{
    [JsonIgnore]
    public string Title => Id switch
    {
        "SequenceNumber" => "Sequence Number",
        "MessageId" => "Message Id",
        "Content" => "Content",
        "Subject" => "Subject",
        "Size" => "Size",
        "DeliveryCount" => "Delivery Count",
        "EnqueueTimeUtc" => "Enqueue time (UTC)",
        "DeadLetterReason" => "Dead-letter reason",
        _ => Id
    };
}
