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

    public static IReadOnlyList<KeyValuePair<ScrollbarPreference, string>> ScrollbarOptions { get; } =
    [
        new(ScrollbarPreference.Narrow, "Narrow, expands on hover"),
        new(ScrollbarPreference.FullSize, "Full size")
    ];

    public static IReadOnlyList<KeyValuePair<MessageFetchOrder, string>> MessageFetchOrderOptions { get; } =
    [
        new(MessageFetchOrder.Earliest, "From Beginning"),
        new(MessageFetchOrder.MostRecent, "Most Recent")
    ];

    public static IReadOnlyList<KeyValuePair<MessageContentFormat, string>> MessageContentFormatOptions { get; } =
    [
        new(MessageContentFormat.Json, "JSON"),
        new(MessageContentFormat.Xml, "XML"),
        new(MessageContentFormat.None, "None")
    ];

    public static IReadOnlyList<KeyValuePair<MessageContentFontPreference, string>> MessageContentFontOptions { get; } =
    [
        new(MessageContentFontPreference.FixedWidth, "Fixed width"),
        new(MessageContentFontPreference.Proportional, "Proportional")
    ];

    public static IReadOnlyList<KeyValuePair<bool, string>> OnOffOptions { get; } =
    [
        new(true, "On"),
        new(false, "Off")
    ];

    public static IReadOnlyList<KeyValuePair<bool, string>> ConnectionDisplayOptions { get; } =
    [
        new(false, "Full strings"),
        new(true, "Masked strings")
    ];

    public static IReadOnlyList<KeyValuePair<bool, string>> ConnectionWindowOptions { get; } =
    [
        new(false, "The same window"),
        new(true, "A separate window")
    ];

    public static IReadOnlyList<KeyValuePair<StartupConnectionPreference, string>> StartupConnectionOptions { get; } =
    [
        new(StartupConnectionPreference.Prompt, "Show Connect dialog"),
        new(StartupConnectionPreference.ConnectToOnlySavedConnection, "Auto-connect if single connection")
    ];

    public static IReadOnlyList<KeyValuePair<bool, string>> ShowHideOptions { get; } =
    [
        new(true, "Show"),
        new(false, "Hide")
    ];

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
