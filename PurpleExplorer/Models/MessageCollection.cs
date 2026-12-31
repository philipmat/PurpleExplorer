namespace PurpleExplorer.Models;

/// <summary>
///     Represents either a subscription or a queue
/// </summary>
public abstract class MessageCollection : ReactiveObject
{
    private readonly MessageSnapshot _messagesSnapshot = new();
    private readonly MessageSnapshot _dlqSnapshot = new();
    private long _dlqCount;

    // These are needed to be set before fetching messages, in the second constructor
    private long _messageCount;
    private bool _isOperationRunning;

    protected MessageCollection() { }

    protected MessageCollection(long messageCount, long dlqCount, DateTimeOffset createdAt) : this()
    {
        _messageCount = messageCount;
        _dlqCount = dlqCount;
        CreatedAt = createdAt;
    }

    public long MessageCount
    {
        get => _messageCount;
        set
        {
            this.RaiseAndSetIfChanged(ref _messageCount, value);
            this.RaisePropertyChanged(nameof(IsEmpty));
        }
    }

    public long DlqCount
    {
        get => _dlqCount;
        set
        {
            this.RaiseAndSetIfChanged(ref _dlqCount, value);
            this.RaisePropertyChanged(nameof(HasDlqMessages));
            this.RaisePropertyChanged(nameof(IsEmpty));
        }
    }

    public bool HasDlqMessages => DlqCount > 0;

    public bool IsEmpty => MessageCount == 0 && DlqCount == 0;

    internal DateTimeOffset CreatedAt { get; private set; }

    public MessageSnapshot GetMessageSnapshot(bool isDlq) => isDlq ? _dlqSnapshot : _messagesSnapshot;

    public void InvalidateMessages(bool isDlq) => GetMessageSnapshot(isDlq).Invalidate();

    public void RemoveMessage(long sequenceNumber)
    {
        if (_messagesSnapshot.Remove(sequenceNumber) && MessageCount > 0) MessageCount--;
    }

    public void RemoveDlqMessage(long sequenceNumber)
    {
        if (_dlqSnapshot.Remove(sequenceNumber) && DlqCount > 0) DlqCount--;
    }

    public void ClearMessages() => _messagesSnapshot.Clear();

    public void ClearDlqMessages() => _dlqSnapshot.Clear();

    internal void RemoveConfirmedMessage(Message message, DateTimeOffset expectedCreatedAt)
    {
        // A refresh may have replaced both snapshots while settlement was in progress.
        if (CreatedAt != expectedCreatedAt) return;
        // The broker confirmed the removal, so the count drops even if the message has left the loaded page.
        GetMessageSnapshot(message.IsDlq).Remove(message.SequenceNumber);
        if (message.IsDlq)
        {
            if (DlqCount > 0) DlqCount--;
        }
        else if (MessageCount > 0)
        {
            MessageCount--;
        }
    }

    /// <summary>
    ///     Runs an operation that receives messages. Two at once would peek-lock each other's messages, so a second one
    ///     is rejected.
    /// </summary>
    internal async Task RunExclusive(Func<Task> operation)
    {
        if (_isOperationRunning)
            throw new InvalidOperationException(
                "Another operation is still running on this queue or subscription. Wait for it to finish and try again.");

        _isOperationRunning = true;
        try
        {
            await operation();
        }
        finally
        {
            _isOperationRunning = false;
        }
    }

    internal void UpdateRuntimeInfo(MessageCollection source)
    {
        if (CreatedAt != source.CreatedAt)
        {
            CreatedAt = source.CreatedAt;
            _messagesSnapshot.Reset();
            _dlqSnapshot.Reset();
        }

        MessageCount = source.MessageCount;
        DlqCount = source.DlqCount;
    }
}
