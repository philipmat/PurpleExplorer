using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PurpleExplorer.Models;

public class AppSettings : INotifyPropertyChanged
{
    private ThemePreference _theme = ThemePreference.System;
    private ScrollbarPreference _scrollbars = ScrollbarPreference.Narrow;
    private bool _showCommandBar = false;
    private bool _openConnectionsInSeparateWindows = false;
    private bool _secureConnectionDisplay = false;
    private StartupConnectionPreference _startupConnection = StartupConnectionPreference.Prompt;
    private int _queueListFetchCount = 100;
    private int _queueMessageFetchCount = 100;
    private int _topicListFetchCount = 100;
    private int _topicMessageFetchCount = 100;
    private MessageFetchOrder _messageFetchOrder = MessageFetchOrder.Earliest;
    private MessageRetrievalPolicy _messageRetrievalPolicy = MessageRetrievalPolicy.EveryTime;
    private double _topicListWidth = 400;
    private string _newSubscriptionPrefix = "test-";
    private string _newSubscriptionSuffix = string.Empty;
    private int _treeFilterHistoryLimit = 10;
    private MessageContentFormat _defaultMessageContentFormat = MessageContentFormat.Json;
    private MessageContentFontPreference _messageContentFont = MessageContentFontPreference.FixedWidth;
    private MessageWindowPreference _messageWindow = MessageWindowPreference.NewWindow;
    private bool _automaticallyFormatMessageContent = true;
    private bool _highlightMessageContentSyntax = true;
    private MessageColumn[] _activeMessageColumns = DefaultActiveMessageColumns();
    private MessageColumn[] _dlqMessageColumns = DefaultDlqMessageColumns();

    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemePreference Theme
    {
        get => _theme;
        set => SetField(ref _theme, value);
    }

    public ScrollbarPreference Scrollbars
    {
        get => _scrollbars;
        set => SetField(ref _scrollbars, value);
    }

    public bool ShowCommandBar
    {
        get => _showCommandBar;
        set => SetField(ref _showCommandBar, value);
    }

    /// <summary>
    ///     When set, a connection made from a window that already shows a namespace opens in a new window instead of
    ///     being added to that window's tree.
    /// </summary>
    public bool OpenConnectionsInSeparateWindows
    {
        get => _openConnectionsInSeparateWindows;
        set => SetField(ref _openConnectionsInSeparateWindows, value);
    }

    public bool SecureConnectionDisplay
    {
        get => _secureConnectionDisplay;
        set => SetField(ref _secureConnectionDisplay, value);
    }

    public StartupConnectionPreference StartupConnection
    {
        get => _startupConnection;
        set => SetField(ref _startupConnection, value);
    }

    public int QueueListFetchCount
    {
        get => _queueListFetchCount;
        set => SetField(ref _queueListFetchCount, value);
    }

    public int QueueMessageFetchCount
    {
        get => _queueMessageFetchCount;
        set => SetField(ref _queueMessageFetchCount, value);
    }

    public int TopicListFetchCount
    {
        get => _topicListFetchCount;
        set => SetField(ref _topicListFetchCount, value);
    }

    public int TopicMessageFetchCount
    {
        get => _topicMessageFetchCount;
        set => SetField(ref _topicMessageFetchCount, value);
    }

    public MessageFetchOrder MessageFetchOrder
    {
        get => _messageFetchOrder;
        set => SetField(ref _messageFetchOrder, value);
    }

    public MessageRetrievalPolicy MessageRetrievalPolicy
    {
        get => _messageRetrievalPolicy;
        set => SetField(ref _messageRetrievalPolicy, value);
    }

    public double TopicListWidth
    {
        get => _topicListWidth;
        set => SetField(ref _topicListWidth, value);
    }

    public string NewSubscriptionPrefix
    {
        get => _newSubscriptionPrefix;
        set => SetField(ref _newSubscriptionPrefix, value);
    }

    public string NewSubscriptionSuffix
    {
        get => _newSubscriptionSuffix;
        set => SetField(ref _newSubscriptionSuffix, value);
    }

    public int TreeFilterHistoryLimit
    {
        get => _treeFilterHistoryLimit;
        set => SetField(ref _treeFilterHistoryLimit, value);
    }

    public MessageContentFormat DefaultMessageContentFormat
    {
        get => _defaultMessageContentFormat;
        set => SetField(ref _defaultMessageContentFormat, value);
    }

    public MessageContentFontPreference MessageContentFont
    {
        get => _messageContentFont;
        set => SetField(ref _messageContentFont, value);
    }

    /// <summary>Whether each message opens in a window of its own, or replaces the one in the open message window.</summary>
    public MessageWindowPreference MessageWindow
    {
        get => _messageWindow;
        set => SetField(ref _messageWindow, value);
    }

    public bool AutomaticallyFormatMessageContent
    {
        get => _automaticallyFormatMessageContent;
        set => SetField(ref _automaticallyFormatMessageContent, value);
    }

    public bool HighlightMessageContentSyntax
    {
        get => _highlightMessageContentSyntax;
        set => SetField(ref _highlightMessageContentSyntax, value);
    }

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
        new("SequenceNumber"), new("MessageId"), new("Content"), new("Label"),
        new("Size"), new("DeliveryCount"), new("EnqueueTimeUtc")
    ];

    private static MessageColumn[] DefaultDlqMessageColumns() =>
    [
        new("SequenceNumber"), new("MessageId"), new("EnqueueTimeUtc"), new("DeadLetterReason"),
        new("Label"), new("Size"), new("DeliveryCount"), new("Content")
    ];

    private static MessageColumn[] NormalizeColumns(MessageColumn[]? columns, MessageColumn[] defaults)
    {
        if (columns is null) return defaults;

        var remaining = defaults.Select(column => column.Id).ToHashSet(StringComparer.Ordinal);
        var normalized = new List<MessageColumn>(defaults.Length);
        foreach (var column in columns)
        {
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
