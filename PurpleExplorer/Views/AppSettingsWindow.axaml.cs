using System.ComponentModel;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Threading;

namespace PurpleExplorer.Views;

public partial class AppSettingsWindow : Window
{
    private readonly List<CheckBox> _columnCheckBoxes = [];

    private AppSettings? _settings;
    private string[] _shownColumnIds = [];
    private bool _showingDlqColumns;
    private int? _dragSourceIndex;
    private Border? _dropTarget;

    public AppSettingsWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => SetColumnSettings((DataContext as AppState)?.AppSettings);
        Closed += (_, _) => SetColumnSettings(null);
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

    public static IReadOnlyList<KeyValuePair<MessageRetrievalPolicy, string>> MessageRetrievalPolicyOptions { get; } =
    [
        new(MessageRetrievalPolicy.EveryTime, "Retrieve every time"),
        new(MessageRetrievalPolicy.OncePerMinute, "Retrieve once per minute"),
        new(MessageRetrievalPolicy.OnDemand, "Retrieve on demand")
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

    public static IReadOnlyList<KeyValuePair<MessageWindowPreference, string>> MessageWindowOptions { get; } =
    [
        new(MessageWindowPreference.NewWindow, "A new window"),
        new(MessageWindowPreference.ReuseWindow, "The same window")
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

    public void SelectMessageColumns(bool dlq)
    {
        SectionList.SelectedItem = MessageColumnsItem;
        _showingDlqColumns = dlq;
        RefreshMessageColumns();
    }

    private void SetColumnSettings(AppSettings? settings)
    {
        if (_settings != null) _settings.PropertyChanged -= OnSettingsPropertyChanged;
        _settings = settings;
        if (_settings == null) return;
        _settings.PropertyChanged += OnSettingsPropertyChanged;
        RefreshMessageColumns();
    }

    private void OnActiveColumnsTabClick(object? sender, RoutedEventArgs e) =>
        SelectMessageColumns(false);

    private void OnDlqColumnsTabClick(object? sender, RoutedEventArgs e) =>
        SelectMessageColumns(true);

    private void OnResetMessageColumnsClick(object? sender, RoutedEventArgs e) =>
        _settings?.ResetMessageColumns(_showingDlqColumns);

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        var targetProperty = _showingDlqColumns ? nameof(AppSettings.DlqMessageColumns) : nameof(AppSettings.ActiveMessageColumns);
        if (e.PropertyName != targetProperty) return;
        Dispatcher.UIThread.Post(RefreshMessageColumns);
    }

    private void RefreshMessageColumns()
    {
        UpdateColumnTabs();
        ClearDropFeedback();
        if (_settings is null) return;

        var columns = _settings.GetMessageColumns(_showingDlqColumns);
        bool canHide = columns.Count(column => column.IsVisible) > 1;
        if (columns.Select(column => column.Id).SequenceEqual(_shownColumnIds))
        {
            // Same rows in the same order: update them in place, so the focused checkbox keeps the keyboard focus.
            for (var index = 0; index < columns.Length; index++)
            {
                _columnCheckBoxes[index].IsChecked = columns[index].IsVisible;
                _columnCheckBoxes[index].IsEnabled = !columns[index].IsVisible || canHide;
            }

            return;
        }

        MessageColumnRows.Children.Clear();
        _columnCheckBoxes.Clear();
        _shownColumnIds = columns.Select(column => column.Id).ToArray();
        for (var index = 0; index < columns.Length; index++)
        {
            var column = columns[index];
            var row = new Border { Classes = { "columnRow" }, Tag = index };
            var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
            var handle = new TextBlock
            {
                Text = "⠿",
                Tag = index,
                Width = 28,
                Height = 30,
                Background = Brushes.Transparent,
                TextAlignment = TextAlignment.Center,
                Padding = new Thickness(0, 4),
                FontSize = 18,
                Opacity = 0.65,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.SizeAll)
            };
            handle.PointerPressed += OnColumnHandlePointerPressed;
            handle.PointerMoved += OnColumnHandlePointerMoved;
            handle.PointerReleased += OnColumnHandlePointerReleased;
            handle.PointerCaptureLost += (_, _) => ClearDropFeedback();

            var checkBox = new CheckBox
            {
                Content = column.Title,
                IsChecked = column.IsVisible,
                IsEnabled = !column.IsVisible || canHide,
                VerticalAlignment = VerticalAlignment.Center,
                Tag = index
            };
            checkBox.Click += OnColumnVisibilityChanged;
            _columnCheckBoxes.Add(checkBox);
            Grid.SetColumn(checkBox, 1);
            layout.Children.Add(handle);
            layout.Children.Add(checkBox);
            row.Child = layout;
            MessageColumnRows.Children.Add(row);
        }
    }

    private void OnColumnVisibilityChanged(object? sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox checkBox || _settings is null || checkBox.Tag is not int index) return;
        var columns = _settings.GetMessageColumns(_showingDlqColumns);
        if (index < 0 || index >= columns.Length) return;
        var isVisible = checkBox.IsChecked == true;
        if (!isVisible && columns.Count(column => column.IsVisible) <= 1)
        {
            RefreshMessageColumns();
            return;
        }

        columns[index] = columns[index] with { IsVisible = isVisible };
        _settings.SetMessageColumns(_showingDlqColumns, columns);
    }

    private void OnColumnHandlePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { Tag: int index } handle ||
            !e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;
        _dragSourceIndex = index;
        e.Pointer.Capture(handle);
        e.Handled = true;
    }

    private void OnColumnHandlePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragSourceIndex is not int source) return;
        var point = e.GetPosition(MessageColumnRows);
        var target = MessageColumnRows.Children.OfType<Border>()
            .FirstOrDefault(row => row.Bounds.Contains(point) && !Equals(row.Tag, source));
        if (ReferenceEquals(target, _dropTarget)) return;
        _dropTarget?.Classes.Remove("dropTarget");
        _dropTarget = target;
        if (target?.Tag is not int index) return;
        target.Classes.Set("below", index > source);
        target.Classes.Add("dropTarget");
    }

    private void OnColumnHandlePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragSourceIndex is not int source || _settings == null) return;
        OnColumnHandlePointerMoved(sender, e);
        var target = _dropTarget?.Tag as int?;
        e.Pointer.Capture(null);
        ClearDropFeedback();
        e.Handled = true;

        if (target is not int destination || source == destination) return;
        var columns = _settings.GetMessageColumns(_showingDlqColumns).ToList();
        var moved = columns[source];
        columns.RemoveAt(source);
        columns.Insert(destination, moved);
        _settings.SetMessageColumns(_showingDlqColumns, columns.ToArray());
    }

    private void ClearDropFeedback()
    {
        _dropTarget?.Classes.Remove("dropTarget");
        _dropTarget = null;
        _dragSourceIndex = null;
    }

    private void UpdateColumnTabs()
    {
        ActiveColumnsTab.Classes.Set("selected", !_showingDlqColumns);
        DlqColumnsTab.Classes.Set("selected", _showingDlqColumns);
    }
}
