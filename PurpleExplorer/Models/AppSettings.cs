using System.ComponentModel;

namespace PurpleExplorer.Models;

public class AppSettings : INotifyPropertyChanged
{
    private ThemePreference _theme = ThemePreference.System;
    private bool _showCommandBar;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemePreference Theme
    {
        get => _theme;
        set
        {
            if (_theme == value) return;
            _theme = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Theme)));
        }
    }

    public bool ShowCommandBar
    {
        get => _showCommandBar;
        set
        {
            if (_showCommandBar == value) return;
            _showCommandBar = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowCommandBar)));
        }
    }

    /// <summary>
    ///     When set, a connection made from a window that already shows a namespace opens in a new window instead of
    ///     being added to that window's tree.
    /// </summary>
    public bool OpenConnectionsInSeparateWindows { get; set; }

    public bool SecureConnectionDisplay { get; set; }

    public StartupConnectionPreference StartupConnection { get; set; } = StartupConnectionPreference.Prompt;

    public int QueueListFetchCount { get; set; } = 100;
    public int QueueMessageFetchCount { get; set; } = 100;

    public int TopicListFetchCount { get; set; } = 100;
    public int TopicMessageFetchCount { get; set; } = 100;
    public double TopicListWidth { get; set; } = 400;
    public string NewSubscriptionPrefix { get; set; } = "test-";
    public string NewSubscriptionSuffix { get; set; } = string.Empty;
    public int TreeFilterHistoryLimit { get; set; } = 10;
    public MessageContentFormat DefaultMessageContentFormat { get; set; } = MessageContentFormat.Json;
    public MessageContentFontPreference MessageContentFont { get; set; } = MessageContentFontPreference.FixedWidth;
    public bool AutomaticallyFormatMessageContent { get; set; } = true;
    public bool HighlightMessageContentSyntax { get; set; } = true;
}
