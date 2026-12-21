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
    private double _topicListWidth = 400;
    private string _newSubscriptionPrefix = "test-";
    private string _newSubscriptionSuffix = string.Empty;
    private int _treeFilterHistoryLimit = 10;
    private MessageContentFormat _defaultMessageContentFormat = MessageContentFormat.Json;
    private MessageContentFontPreference _messageContentFont = MessageContentFontPreference.FixedWidth;
    private bool _automaticallyFormatMessageContent = true;
    private bool _highlightMessageContentSyntax = true;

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

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
