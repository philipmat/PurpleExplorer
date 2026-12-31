namespace PurpleExplorer.Models;

/// <summary>A successfully fetched tab, retained independently from the other tab.</summary>
public sealed class MessageSnapshot
{
    private int _generation;
    private int _latestRequest;
    private int _limit;
    private MessageFetchOrder _order;
    private List<Message> _messages = [];

    public IReadOnlyList<Message> Messages => _messages;
    public DateTimeOffset? UpdatedAt { get; private set; }
    public bool RetrieveAll { get; private set; }
    public bool Failed { get; private set; }
    public bool Invalid { get; private set; }

    // A bounded fallback changes the current results, but future refreshes still offer Retrieve All.
    internal bool PreferRetrieveAll { get; private set; }

    public bool ShouldFetch(MessageRetrievalPolicy policy, int limit, MessageFetchOrder order, DateTimeOffset now) =>
        !IsUsable(limit, order) || policy == MessageRetrievalPolicy.EveryTime ||
        (policy == MessageRetrievalPolicy.OncePerMinute && now - UpdatedAt >= TimeSpan.FromMinutes(1));

    public bool IsUsable(int limit, MessageFetchOrder order) => UpdatedAt != null && !Invalid && !Failed &&
        (RetrieveAll || (_limit == limit && _order == order));

    public int BeginRequest() => _latestRequest = ++_generation;

    public bool TryStore(int generation, IEnumerable<Message> messages, bool retrieveAll, int limit, MessageFetchOrder order)
    {
        if (generation != _generation)
        {
            // A removal or invalidation overtook the latest request, so nothing newer will bring in its results.
            if (generation == _latestRequest) Invalid = true;
            return false;
        }

        Store(messages, retrieveAll, limit, order);
        return true;
    }

    public void Store(IEnumerable<Message> messages, bool retrieveAll, int limit, MessageFetchOrder order)
    {
        _messages = messages.ToList();
        RetrieveAll = retrieveAll;
        PreferRetrieveAll |= retrieveAll;
        _limit = limit;
        _order = order;
        UpdatedAt = DateTimeOffset.Now;
        Invalid = false;
        Failed = false;
    }

    public void MarkRefreshFailed() => MarkFailed(BeginRequest());

    public void MarkFailed(int generation)
    {
        if (generation == _generation) Failed = true;
    }

    public void Invalidate()
    {
        _generation++;
        Invalid = true;
    }

    public bool Remove(long sequenceNumber)
    {
        _generation++;
        int index = _messages.FindIndex(message => message.SequenceNumber == sequenceNumber);
        if (index < 0) return false;
        _messages.RemoveAt(index);
        if (!RetrieveAll) Invalid = true;
        return true;
    }

    public void Clear()
    {
        _generation++;
        _messages = [];
    }

    internal void Reset()
    {
        Clear();
        UpdatedAt = null;
        RetrieveAll = false;
        PreferRetrieveAll = false;
        Failed = false;
        Invalid = false;
    }
}
