using Message = PurpleExplorer.Models.Message;

namespace PurpleExplorer.Helpers.Demo;

/// <summary>
///     A demo queue or subscription with its active and dead-letter messages.
///     Receive-style operations scan messages in order and bump the delivery count of every scanned message
///     they do not complete, like the real helpers whose peek-locks expire.
/// </summary>
public sealed class DemoEntity(string name, long firstSequenceNumber)
{
    private readonly List<DemoMessage> _activeMessages = [];
    private readonly List<DemoMessage> _deadLetterMessages = [];
    private long _nextSequenceNumber = firstSequenceNumber;

    public string Name { get; } = name;
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public long ActiveMessageCount => _activeMessages.Count;
    public long DeadLetterMessageCount => _deadLetterMessages.Count;

    public long SizeInBytes
        => _activeMessages.Concat(_deadLetterMessages).Sum(message => message.Body.ToMemory().Length);

    public void Enqueue(DemoMessage message, DateTimeOffset? enqueuedTime = null) =>
        _activeMessages.Add(Stamp(message, enqueuedTime));

    public void EnqueueDeadLetter(DemoMessage message, DateTimeOffset enqueuedTime) =>
        _deadLetterMessages.Add(Stamp(message, enqueuedTime));

    public IList<Message> Peek(bool isDlq, int? maxCount, MessageFetchOrder order)
    {
        IEnumerable<DemoMessage> messages = Messages(isDlq);
        if (maxCount == null || order == MessageFetchOrder.MostRecent)
            messages = messages.OrderByDescending(message => message.EnqueuedTime)
                .ThenByDescending(message => message.SequenceNumber);

        if (maxCount is int limit)
            messages = messages.Take(limit);

        return messages.Select(message => message.ToMessage(isDlq)).ToList();
    }

    public void Remove(bool isDlq, long sequenceNumber, DateTimeOffset expectedCreatedAt)
    {
        BaseHelper.EnsureEntityCreationTime(expectedCreatedAt, CreatedAt);
        if (Take(Messages(isDlq), message => message.SequenceNumber == sequenceNumber) == null)
            throw MessageNotFound();
    }

    public IList<long> RemoveSelected(bool isDlq, IEnumerable<long> sequenceNumbers, DateTimeOffset expectedCreatedAt)
    {
        BaseHelper.EnsureEntityCreationTime(expectedCreatedAt, CreatedAt);
        var remaining = new HashSet<long>(sequenceNumbers);
        var removed = new List<long>();
        List<DemoMessage> messages = Messages(isDlq);
        for (var index = 0; index < messages.Count && remaining.Count > 0;)
        {
            DemoMessage message = messages[index];
            if (remaining.Remove(message.SequenceNumber))
            {
                messages.RemoveAt(index);
                removed.Add(message.SequenceNumber);
                continue;
            }

            message.DeliveryCount++;
            index++;
        }

        return removed;
    }

    public long Clear(bool isDlq)
    {
        List<DemoMessage> messages = Messages(isDlq);
        long count = messages.Count;
        messages.Clear();
        return count;
    }

    public void DeadLetter(long sequenceNumber, DateTimeOffset expectedCreatedAt)
    {
        BaseHelper.EnsureEntityCreationTime(expectedCreatedAt, CreatedAt);
        DemoMessage message = Take(_activeMessages, item => item.SequenceNumber == sequenceNumber)
            ?? throw MessageNotFound();

        message.DeliveryCount++;
        _deadLetterMessages.Add(message);
    }

    public DemoMessage TakeDeadLetter(long sequenceNumber, DateTimeOffset expectedCreatedAt)
    {
        BaseHelper.EnsureEntityCreationTime(expectedCreatedAt, CreatedAt);
        return Take(_deadLetterMessages, message => message.SequenceNumber == sequenceNumber) ?? throw MessageNotFound();
    }

    public IList<DemoMessage> TakeAllDeadLetters()
    {
        List<DemoMessage> messages = _deadLetterMessages.ToList();
        _deadLetterMessages.Clear();
        return messages;
    }

    private List<DemoMessage> Messages(bool isDlq) => isDlq ? _deadLetterMessages : _activeMessages;

    private DemoMessage Stamp(DemoMessage message, DateTimeOffset? enqueuedTime) => message with
    {
        SequenceNumber = _nextSequenceNumber++,
        EnqueuedTime = enqueuedTime ?? DateTimeOffset.UtcNow
    };

    private static InvalidOperationException MessageNotFound() =>
        new("The selected message could not be found. Refresh the messages and try again.");

    private static DemoMessage? Take(List<DemoMessage> messages, Predicate<DemoMessage> match)
    {
        int index = messages.FindIndex(match);
        int scannedCount = index < 0 ? messages.Count : index;
        for (var scanned = 0; scanned < scannedCount; scanned++)
            messages[scanned].DeliveryCount++;

        if (index < 0) return null;

        DemoMessage found = messages[index];
        messages.RemoveAt(index);
        return found;
    }
}
