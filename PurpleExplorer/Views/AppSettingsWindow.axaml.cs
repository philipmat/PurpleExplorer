using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using PurpleExplorer.Models;

namespace PurpleExplorer.Views;

public partial class AppSettingsWindow : Window
{
    public AppSettingsWindow()
    {
        InitializeComponent();
#if DEBUG
        this.AttachDevTools();
#endif
    }

    public static IReadOnlyList<ThemePreference> ThemeOptions { get; } = Enum.GetValues<ThemePreference>();

    public static IReadOnlyList<KeyValuePair<MessageContentFormat, string>> MessageContentFormatOptions { get; } =
    [
        new(MessageContentFormat.Json, "JSON"),
        new(MessageContentFormat.Xml, "XML")
    ];

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
