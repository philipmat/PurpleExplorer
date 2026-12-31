using System.Runtime.CompilerServices;

namespace PurpleExplorer.Models;

public class AppSettings : INotifyPropertyChanged
{
    private MessageColumn[] _activeMessageColumns = DefaultActiveMessageColumns();
    private MessageColumn[] _dlqMessageColumns = DefaultDlqMessageColumns();

    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemePreference Theme
    {
        get;
        set => SetField(ref field, value);
    } = ThemePreference.System;

    public ScrollbarPreference Scrollbars
    {
        get;
        set => SetField(ref field, value);
    } = ScrollbarPreference.Narrow;

    public bool ShowCommandBar
    {
        get;
        set => SetField(ref field, value);
    } = false;

    /// <summary>
    ///     When set, a connection made from a window that already shows a namespace opens in a new window instead of
    ///     being added to that window's tree.
    /// </summary>
    public bool OpenConnectionsInSeparateWindows
    {
        get;
        set => SetField(ref field, value);
    } = false;

    public bool SecureConnectionDisplay
    {
        get;
        set => SetField(ref field, value);
    } = false;

    public StartupConnectionPreference StartupConnection
    {
        get;
        set => SetField(ref field, value);
    } = StartupConnectionPreference.Prompt;

    public int QueueListFetchCount
    {
        get;
        set => SetField(ref field, value);
    } = 100;

    public int QueueMessageFetchCount
    {
        get;
        set => SetField(ref field, value);
    } = 100;

    public int TopicListFetchCount
    {
        get;
        set => SetField(ref field, value);
    } = 100;

    public int TopicMessageFetchCount
    {
        get;
        set => SetField(ref field, value);
    } = 100;

    public MessageFetchOrder MessageFetchOrder
    {
        get;
        set => SetField(ref field, value);
    } = MessageFetchOrder.Earliest;

    public MessageRetrievalPolicy MessageRetrievalPolicy
    {
        get;
        set => SetField(ref field, value);
    } = MessageRetrievalPolicy.EveryTime;

    public double TopicListWidth
    {
        get;
        set => SetField(ref field, value);
    } = 400;

    public double LogPanelHeight
    {
        get;
        set => SetField(ref field, value);
    } = 100;

    public string NewSubscriptionPrefix
    {
        get;
        set => SetField(ref field, value);
    } = "test-";

    public string NewSubscriptionSuffix
    {
        get;
        set => SetField(ref field, value);
    } = string.Empty;

    public int TreeFilterHistoryLimit
    {
        get;
        set => SetField(ref field, value);
    } = 10;

    public MessageContentFormat DefaultMessageContentFormat
    {
        get;
        set => SetField(ref field, value);
    } = MessageContentFormat.Json;

    public MessageContentFontPreference MessageContentFont
    {
        get;
        set => SetField(ref field, value);
    } = MessageContentFontPreference.FixedWidth;

    /// <summary>Whether each message opens in a window of its own, or replaces the one in the open message window.</summary>
    public MessageWindowPreference MessageWindow
    {
        get;
        set => SetField(ref field, value);
    } = MessageWindowPreference.NewWindow;

    public bool AutomaticallyFormatMessageContent
    {
        get;
        set => SetField(ref field, value);
    } = true;

    public bool HighlightMessageContentSyntax
    {
        get;
        set => SetField(ref field, value);
    } = true;

    public MessageColumn[] ActiveMessageColumns
    {
        get => _activeMessageColumns;
        set => SetField(ref _activeMessageColumns, NormalizeColumns(value, DefaultActiveMessageColumns()));
    }

    public MessageColumn[] DlqMessageColumns
    {
        get => _dlqMessageColumns;
        set => SetField(ref _dlqMessageColumns, NormalizeColumns(value, DefaultDlqMessageColumns()));
    }

    public MessageColumn[] GetMessageColumns(bool dlq) =>
        (dlq ? _dlqMessageColumns : _activeMessageColumns).ToArray();

    public void SetMessageColumns(bool dlq, MessageColumn[] columns)
    {
        if (dlq) DlqMessageColumns = columns;
        else ActiveMessageColumns = columns;
    }

    public void ResetMessageColumns(bool dlq)
    {
        if (dlq) DlqMessageColumns = DefaultDlqMessageColumns();
        else ActiveMessageColumns = DefaultActiveMessageColumns();
    }

    private static MessageColumn[] DefaultActiveMessageColumns() =>
    [
        new("SequenceNumber"), new("MessageId"), new("Content"), new("Subject"),
        new("Size"), new("DeliveryCount"), new("EnqueueTimeUtc")
    ];

    private static MessageColumn[] DefaultDlqMessageColumns() =>
    [
        new("SequenceNumber"), new("MessageId"), new("EnqueueTimeUtc"), new("DeadLetterReason"),
        new("Subject"), new("Size"), new("DeliveryCount"), new("Content")
    ];

    private static MessageColumn[] NormalizeColumns(MessageColumn[]? columns, MessageColumn[] defaults)
    {
        if (columns is null) return defaults;

        var remaining = defaults.Select(column => column.Id).ToHashSet(StringComparer.Ordinal);
        var normalized = new List<MessageColumn>(defaults.Length);
        foreach (var saved in columns)
        {
            // Layouts saved before the Label column was renamed still use its old id.
            var column = saved?.Id == "Label" ? saved with { Id = "Subject" } : saved;
            if (column is not null && remaining.Remove(column.Id)) normalized.Add(column);
        }

        // New columns appear after the user's saved layout, in their default order.
        normalized.AddRange(defaults.Where(column => remaining.Contains(column.Id)));
        return normalized.Any(column => column.IsVisible) ? normalized.ToArray() : defaults;
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
