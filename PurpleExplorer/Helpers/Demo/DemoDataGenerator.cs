using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace PurpleExplorer.Helpers.Demo;

/// <summary>
///     Seeds a demo namespace with an online-store style set of topics, subscriptions and queues.
///     The data is deterministic per namespace name, and a few entities have fixed counts to cover edge cases.
/// </summary>
internal static class DemoDataGenerator
{
    private const string MaxDeliveryCountExceeded = "MaxDeliveryCountExceeded";

    private static readonly (string Name, string[] Subscriptions)[] TopicDefinitions =
    [
        ("audit.events", ["archive", "compliance", "siem-export"]),
        ("customers.registered", ["analytics", "crm-sync", "fraud-screening", "welcome-email"]),
        ("customers.updated", ["analytics", "crm-sync", "search-indexer"]),
        ("inventory.adjusted", ["analytics", "reorder-planner", "warehouse-sync"]),
        ("inventory.low-stock", ["notifications", "purchasing"]),
        ("invoices.issued", ["accounting", "archive", "email-dispatch", "pdf-renderer"]),
        ("legacy.sync", []),
        ("notifications.email", ["audit", "sendgrid-relay"]),
        ("notifications.push", ["audit", "mobile-gateway"]),
        ("orders.cancelled", ["analytics", "billing", "fulfillment", "notifications"]),
        ("orders.created", ["analytics", "billing", "fraud-screening", "fulfillment", "loyalty-points", "notifications"]),
        ("orders.shipped", ["analytics", "customer-portal", "notifications"]),
        ("payments.authorized", ["analytics", "ledger", "order-orchestrator"]),
        ("payments.failed", ["ledger", "notifications", "retry-processor"]),
        ("payments.refunded", ["analytics", "ledger", "notifications"]),
        ("reports.daily", ["finance-dashboard", "ops-dashboard"]),
        ("returns.requested", ["notifications", "refund-processor", "warehouse-sync"]),
        // Subscription names match the default "test-" prefix, so they can be deleted without the extra prompt.
        ("sandbox", ["test-alice", "test-bob", "test-load-check"]),
        ("search.reindex", ["customers-indexer", "products-indexer"]),
        ("shipments.tracking", ["carrier-dhl", "carrier-ups", "customer-portal"])
    ];

    private static readonly string[] QueueNames =
        ["email-outbox", "image-resize-jobs", "pdf-render-jobs", "scheduled-reports", "webhook-deliveries"];

    // Fixed so every namespace covers the same edge cases. Everything else gets random counts.
    private static readonly Dictionary<string, (int Active, int DeadLetters)> FixedCounts = new()
    {
        ["audit.events/archive"] = (480, 0), // more than the default fetch count of 100
        ["orders.created/fulfillment"] = (64, 3),
        ["payments.failed/retry-processor"] = (0, 37), // dead-letters only
        ["reports.daily/finance-dashboard"] = (0, 0), // a topic without any messages
        ["reports.daily/ops-dashboard"] = (0, 0),
        ["image-resize-jobs"] = (0, 0),
        ["webhook-deliveries"] = (12, 64)
    };

    private static readonly (string Reason, string Description)[] DeadLetterReasons =
    [
        (MaxDeliveryCountExceeded, "Message could not be consumed after 10 delivery attempts."),
        ("TTLExpiredException", "The message expired and was dead lettered."),
        ("DeserializationFailed", "Unexpected character encountered while parsing value: <. Path '', line 0, position 0."),
        ("ValidationFailed", "Field 'currency' must be a three-letter ISO 4217 code."),
        ("HandlerTimeout", "Processing did not finish within the 00:05:00 lock duration.")
    ];

    private static readonly string[] Carriers = ["AusPost", "DHL", "FedEx", "UPS"];
    private static readonly string[] Cities = ["Amsterdam", "Austin", "Berlin", "Melbourne", "Osaka", "Toronto"];
    private static readonly string[] Currencies = ["AUD", "EUR", "GBP", "USD"];
    private static readonly string[] FirstNames = ["Alex", "Casey", "Jamie", "Jordan", "Morgan", "Riley", "Sam", "Taylor"];
    private static readonly string[] LastNames = ["Chen", "Garcia", "Kowalski", "Nguyen", "Okafor", "Patel", "Silva", "Smith"];
    private static readonly string[] Warehouses = ["AMS-01", "DAL-03", "MEL-01", "SYD-02"];

    private static readonly string[] Products =
    [
        "Desk Lamp", "Ergonomic Chair", "Mechanical Keyboard", "Monitor Arm", "Noise-Cancelling Headphones",
        "Standing Desk", "USB-C Hub", "Webcam"
    ];

    public static DemoNamespace CreateNamespace(string name)
    {
        var random = new Random(StableSeed(name));
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var demoNamespace = new DemoNamespace(name, now.AddDays(-random.Next(200, 900)));

        foreach ((string topicName, string[] subscriptionNames) in TopicDefinitions)
        {
            var topic = new DemoTopic(topicName) { CreatedAt = now.AddDays(-random.Next(30, 200)) };
            foreach (string subscriptionName in subscriptionNames)
            {
                topic.Subscriptions.Add(
                    subscriptionName,
                    CreateEntity(topicName, subscriptionName, $"{topicName}/{subscriptionName}", random, now));
            }

            demoNamespace.Topics.Add(topicName, topic);
        }

        foreach (string queueName in QueueNames)
            demoNamespace.Queues.Add(queueName, CreateEntity(queueName, queueName, queueName, random, now));

        return demoNamespace;
    }

    private static DemoEntity CreateEntity(
        string eventSource,
        string name,
        string path,
        Random random,
        DateTimeOffset now)
    {
        var entity = new DemoEntity(name, random.Next(1, 50_000)) { CreatedAt = now.AddDays(-random.Next(1, 30)) };
        (int active, int deadLetters) = FixedCounts.TryGetValue(path, out (int, int) counts)
            ? counts
            : (RandomActiveCount(random), RandomDeadLetterCount(random));

        // Dead-letters are the oldest messages; active messages follow, up to a few minutes ago.
        int total = active + deadLetters;
        DateTimeOffset start = now.AddHours(-random.Next(6, 7 * 24));
        TimeSpan step = (now.AddMinutes(-2) - start) / Math.Max(total, 1);
        for (int index = 0; index < total; index++)
        {
            DateTimeOffset enqueuedTime = start + step * index + step * random.NextDouble();
            DemoMessage message = CreateMessage(eventSource, enqueuedTime, random);
            if (index < deadLetters)
            {
                (string reason, string description) = Pick(random, DeadLetterReasons);
                message = message.WithDeadLetterReason(reason, description);
                message.DeliveryCount = reason == MaxDeliveryCountExceeded ? 10 : random.Next(1, 4);
                entity.EnqueueDeadLetter(message, enqueuedTime);
            }
            else
            {
                message.DeliveryCount = random.NextDouble() < 0.15 ? random.Next(1, 4) : 0;
                entity.Enqueue(message, enqueuedTime);
            }
        }

        return entity;
    }

    private static int RandomActiveCount(Random random) => random.NextDouble() switch
    {
        < 0.40 => 0,
        < 0.75 => random.Next(1, 16),
        < 0.93 => random.Next(16, 81),
        _ => random.Next(120, 261)
    };

    private static int RandomDeadLetterCount(Random random) => random.NextDouble() switch
    {
        < 0.65 => 0,
        < 0.90 => random.Next(1, 9),
        _ => random.Next(10, 41)
    };

    private static DemoMessage CreateMessage(string eventSource, DateTimeOffset occurredAt, Random random)
    {
        string messageId = NewGuid(random).ToString();
        string eventType = ToPascalCase(eventSource);
        JsonObject payload = CreatePayload(eventSource, occurredAt, random);

        // Mostly well-formed JSON, plus the content types and broken bodies the message viewer has to cope with.
        (string? contentType, string body) = random.NextDouble() switch
        {
            < 0.03 => ("application/json", Truncate(payload.ToJsonString())),
            < 0.07 => ("text/plain", $"{eventType} {messageId} forwarded by the legacy adapter."),
            < 0.15 => ((string?)null, payload.ToJsonString()),
            < 0.20 => ("application/cloudevents+json; charset=utf-8",
                ToCloudEvent(eventSource, messageId, occurredAt, payload).ToJsonString()),
            < 0.25 => ("text/xml", ToXmlDocument(eventType, payload)),
            _ when eventSource.StartsWith("invoices.", StringComparison.Ordinal) =>
                ("application/xml", ToXmlDocument("Invoice", payload)),
            _ => ("application/json", payload.ToJsonString())
        };

        var properties = new Dictionary<string, object>();
        if (random.NextDouble() >= 0.1)
        {
            properties["EventType"] = eventType;
            properties["Source"] = $"{Domain(eventSource)}-service";
            properties["SchemaVersion"] = $"1.{random.Next(0, 4)}";
            if (random.NextDouble() < 0.5) properties["TenantId"] = $"tenant-{random.Next(1, 6):00}";
            if (random.NextDouble() < 0.3) properties["Priority"] = random.Next(1, 6);
            if (random.NextDouble() < 0.2) properties["IsReplay"] = random.Next(2) == 0;
        }

        return new DemoMessage
        {
            Body = BinaryData.FromString(body),
            MessageId = messageId,
            CorrelationId = random.NextDouble() < 0.6 ? NewGuid(random).ToString() : null,
            Subject = random.NextDouble() < 0.8 ? eventType : null,
            ContentType = contentType,
            TimeToLive = Pick(random, [TimeSpan.FromDays(14), TimeSpan.FromDays(1), TimeSpan.FromHours(1)]),
            Properties = properties
        };
    }

    private static JsonObject CreatePayload(string eventSource, DateTimeOffset occurredAt, Random random)
    {
        string occurred = occurredAt.ToString("O");
        string action = eventSource.Contains('.') ? eventSource[(eventSource.IndexOf('.') + 1)..] : eventSource;
        return Domain(eventSource) switch
        {
            "orders" => new JsonObject
            {
                ["orderId"] = Id(random, "ORD"),
                ["customerId"] = Id(random, "CUS"),
                ["status"] = action,
                ["currency"] = Pick(random, Currencies),
                // Occasionally a very large order, to exercise long message bodies.
                ["lines"] = Lines(random, random.NextDouble() < 0.02 ? 150 : random.Next(1, 5)),
                ["placedAt"] = occurred
            },
            "payments" => new JsonObject
            {
                ["paymentId"] = Id(random, "PAY"),
                ["orderId"] = Id(random, "ORD"),
                ["amount"] = Money(random),
                ["currency"] = Pick(random, Currencies),
                ["method"] = Pick(random, ["card", "paypal", "bank-transfer"]),
                ["failureCode"] = action == "failed" ? Pick(random, ["card_declined", "insufficient_funds"]) : null,
                ["processedAt"] = occurred
            },
            "customers" => Customer(random, occurred),
            "inventory" => new JsonObject
            {
                ["sku"] = Id(random, "SKU"),
                ["warehouse"] = Pick(random, Warehouses),
                ["quantityDelta"] = random.Next(-20, 50),
                ["quantityOnHand"] = random.Next(0, 400),
                ["reorderPoint"] = 25,
                ["adjustedAt"] = occurred
            },
            "invoices" => new JsonObject
            {
                ["invoiceNumber"] = Id(random, "INV"),
                ["orderId"] = Id(random, "ORD"),
                ["currency"] = Pick(random, Currencies),
                ["lines"] = Lines(random, random.Next(1, 4)),
                ["taxRate"] = 0.1,
                ["issuedAt"] = occurred,
                ["dueDate"] = occurredAt.AddDays(30).ToString("yyyy-MM-dd")
            },
            "shipments" => new JsonObject
            {
                ["shipmentId"] = Id(random, "SHP"),
                ["orderId"] = Id(random, "ORD"),
                ["carrier"] = Pick(random, Carriers),
                ["trackingNumber"] = $"1Z{random.NextInt64(100_000_000_000, 999_999_999_999)}",
                ["status"] = Pick(random, ["picked-up", "in-transit", "out-for-delivery", "delivered"]),
                ["location"] = new JsonObject { ["city"] = Pick(random, Cities) },
                ["updatedAt"] = occurred
            },
            "returns" => new JsonObject
            {
                ["returnId"] = Id(random, "RET"),
                ["orderId"] = Id(random, "ORD"),
                ["reason"] = Pick(random, ["damaged", "wrong-item", "no-longer-needed"]),
                ["lines"] = Lines(random, random.Next(1, 3)),
                ["requestedAt"] = occurred
            },
            "notifications" or "email" => new JsonObject
            {
                ["notificationId"] = Id(random, "NTF"),
                ["channel"] = action == "push" ? "push" : "email",
                ["recipient"] = Customer(random, occurred)["email"]!.DeepClone(),
                ["template"] = Pick(random, ["order-confirmation", "shipping-update", "password-reset"]),
                ["locale"] = Pick(random, ["en-AU", "en-US", "de-DE", "ja-JP"])
            },
            "audit" => new JsonObject
            {
                ["actor"] = $"svc-{Pick(random, ["orders", "billing", "admin-portal"])}",
                ["action"] = Pick(random, ["read", "update", "delete", "export"]),
                ["resource"] = $"/customers/{Id(random, "CUS")}",
                ["ipAddress"] = $"10.{random.Next(0, 256)}.{random.Next(0, 256)}.{random.Next(1, 255)}",
                ["occurredAt"] = occurred
            },
            "image" => new JsonObject
            {
                ["blobPath"] = $"product-images/{Id(random, "SKU")}/original.jpg",
                ["widths"] = new JsonArray(160, 480, 1200)
            },
            "pdf" => new JsonObject
            {
                ["documentId"] = Id(random, "INV"),
                ["template"] = "invoice-v3",
                ["pageSize"] = Pick(random, ["A4", "Letter"])
            },
            "webhook" => new JsonObject
            {
                ["endpoint"] = $"https://hooks.example.com/{Id(random, "WH")}",
                ["eventType"] = Pick(random, ["order.created", "order.shipped", "payment.failed"]),
                ["attempt"] = random.Next(1, 6),
                ["lastStatusCode"] = Pick(random, [500, 502, 503, 504])
            },
            _ => new JsonObject
            {
                ["id"] = Id(random, "EVT"),
                ["name"] = action,
                ["note"] = "Sample message generated in demo mode.",
                ["createdAt"] = occurred
            }
        };
    }

    private static JsonObject Customer(Random random, string occurred)
    {
        string firstName = Pick(random, FirstNames);
        string lastName = Pick(random, LastNames);
        return new JsonObject
        {
            ["customerId"] = Id(random, "CUS"),
            ["firstName"] = firstName,
            ["lastName"] = lastName,
            ["email"] = $"{firstName}.{lastName}{random.Next(1, 100)}@example.com".ToLowerInvariant(),
            ["marketingOptIn"] = random.Next(2) == 0,
            ["address"] = new JsonObject { ["city"] = Pick(random, Cities) },
            ["changedAt"] = occurred
        };
    }

    private static JsonArray Lines(Random random, int count)
    {
        var lines = new JsonArray();
        for (int index = 0; index < count; index++)
        {
            lines.Add(new JsonObject
            {
                ["sku"] = Id(random, "SKU"),
                ["name"] = Pick(random, Products),
                ["quantity"] = random.Next(1, 4),
                ["unitPrice"] = Money(random)
            });
        }

        return lines;
    }

    private static JsonObject ToCloudEvent(string eventSource, string id, DateTimeOffset time, JsonObject data) => new()
    {
        ["specversion"] = "1.0",
        ["type"] = $"com.example.{eventSource}",
        ["source"] = $"/{Domain(eventSource)}-service",
        ["id"] = id,
        ["time"] = time.ToString("O"),
        ["datacontenttype"] = "application/json",
        ["data"] = data
    };

    private static string ToXmlDocument(string rootName, JsonObject payload) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>" + ToXml(rootName, payload).ToString(SaveOptions.DisableFormatting);

    private static XElement ToXml(string name, JsonNode? node) => node switch
    {
        JsonObject properties => new XElement(name, properties.Select(property => ToXml(property.Key, property.Value))),
        JsonArray items => new XElement(name, items.Select(item => ToXml(name.TrimEnd('s'), item))),
        _ => new XElement(name, node?.ToString())
    };

    private static string Domain(string eventSource) => eventSource.Split('.', '-')[0];

    private static string ToPascalCase(string eventSource) => string.Concat(eventSource
        .Split('.', '-')
        .Where(part => part.Length > 0)
        .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));

    private static string Truncate(string json) => json[..(json.Length * 2 / 3)];

    private static string Id(Random random, string prefix) => $"{prefix}-{random.Next(100_000, 1_000_000)}";

    private static decimal Money(Random random) => Math.Round((decimal)(random.NextDouble() * 495 + 5), 2);

    private static T Pick<T>(Random random, T[] items) => items[random.Next(items.Length)];

    private static Guid NewGuid(Random random)
    {
        var bytes = new byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }

    // string.GetHashCode is randomized per process; FNV-1a keeps the data stable between runs.
    private static int StableSeed(string text)
    {
        uint hash = 2166136261;
        foreach (char character in text)
            hash = (hash ^ character) * 16777619;
        return unchecked((int)hash);
    }
}
