using Message = PurpleExplorer.Models.Message;

namespace PurpleExplorer.Helpers.Demo;

/// <summary>
///     A message stored by <see cref="DemoServiceBus" />. Instances are treated as immutable except for
///     <see cref="DeliveryCount" />, so a message can be cloned with <c>with</c> when it moves between entities.
/// </summary>
public sealed record DemoMessage
{
    public const string DeadLetterReasonProperty = "DeadLetterReason";
    public const string DeadLetterErrorDescriptionProperty = "DeadLetterErrorDescription";

    public required BinaryData Body { get; init; }
    public required string MessageId { get; init; }
    public string? CorrelationId { get; init; }
    public string? Subject { get; init; }
    public string? ContentType { get; init; }
    public TimeSpan TimeToLive { get; init; } = TimeSpan.FromDays(14);
    public IReadOnlyDictionary<string, object> Properties { get; init; } = new Dictionary<string, object>();
    public long SequenceNumber { get; init; }
    public DateTimeOffset EnqueuedTime { get; init; }
    public int DeliveryCount { get; set; }

    public static DemoMessage FromAzureMessage(ServiceBusMessage message) => new()
    {
        Body = message.Body,
        MessageId = message.MessageId ?? Guid.NewGuid().ToString("N"),
        CorrelationId = message.CorrelationId,
        Subject = message.Subject,
        ContentType = message.ContentType,
        // An unset TTL means "use the entity default", which is 14 days for a new entity.
        TimeToLive = message.TimeToLive == TimeSpan.MaxValue ? TimeSpan.FromDays(14) : message.TimeToLive,
        Properties = new Dictionary<string, object>(message.ApplicationProperties)
    };

    public DemoMessage WithDeadLetterReason(string? reason, string? description)
    {
        var properties = new Dictionary<string, object>(Properties);
        if (reason != null) properties[DeadLetterReasonProperty] = reason;
        if (description != null) properties[DeadLetterErrorDescriptionProperty] = description;
        return this with { Properties = properties };
    }

    /// <summary>
    ///     Mirrors <c>new ServiceBusMessage(ServiceBusReceivedMessage)</c> when a DLQ message is sent again:
    ///     the copy is a new message without the broker-set dead-letter properties.
    /// </summary>
    /// <param name="body">Replacement payload; null keeps the original body.</param>
    public DemoMessage ToResubmittedMessage(string? body = null) => this with
    {
        Body = body is null ? Body : BinaryData.FromString(body),
        DeliveryCount = 0,
        Properties = Properties
            .Where(property => property.Key is not (DeadLetterReasonProperty or DeadLetterErrorDescriptionProperty))
            .ToDictionary(property => property.Key, property => property.Value)
    };

    public Message ToMessage(bool isDlq)
    {
        ServiceBusReceivedMessage receivedMessage = ServiceBusModelFactory.ServiceBusReceivedMessage(
            Body,
            MessageId,
            correlationId: CorrelationId,
            subject: Subject,
            contentType: ContentType,
            timeToLive: TimeToLive,
            properties: new Dictionary<string, object>(Properties),
            deliveryCount: DeliveryCount,
            sequenceNumber: SequenceNumber,
            enqueuedTime: EnqueuedTime);
        return new Message(receivedMessage, isDlq);
    }
}
