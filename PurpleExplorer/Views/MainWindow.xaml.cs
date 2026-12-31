using System.ComponentModel;
using System.Windows.Input;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MsBox.Avalonia.Enums;

namespace PurpleExplorer.Views;

public class MainWindow : Window
{
    private const int CascadeLength = 8;

    // Shared by all main windows, so that reusing the message window leaves only one in the whole app.
    private static readonly List<MessageDetailsWindow> MessageWindows = [];

    private readonly MenuFlyout _treeFilterHistory;
    private readonly ObservableCollection<MenuItem> _treeFilterItems = [];

    private MainWindowViewModel? _viewModel;
    private MessageGridColumns? _activeColumns;
    private MessageGridColumns? _dlqColumns;
    private bool _isClearingSelection;
    private bool _isConfirmingClose;

    public MainWindow()
    {
        InitializeComponent();
        _treeFilterHistory = (MenuFlyout)this.FindControl<DropDownButton>("TreeFilterHistoryButton")!.Flyout!;
        _treeFilterHistory.ItemsSource = _treeFilterItems;
#if DEBUG
        this.AttachDevTools();
#endif
        RegisterMenuKeyBindings();
        AddHandler(KeyDownEvent, TreeFilterShortcut_KeyDown, RoutingStrategies.Tunnel);
        if (!OperatingSystem.IsMacOS()) AddHandler(KeyDownEvent, ExportShortcut_KeyDown, RoutingStrategies.Tunnel);
        Opened += MainWindow_Opened;
        Activated += (_, _) => WindowHelper.OnMainWindowActivated(this);
        Closing += MainWindow_Closing;
        Closed += (_, _) =>
        {
            DetachMessageColumns();
            CloseMessageWindows();
            WindowHelper.OnMainWindowClosed(this);
        };
        DataContextChanged += MainWindow_DataContextChanged;
    }

    /// <summary>Whether to show the Connect dialog once the window opens; off for windows opened for a connection.</summary>
    public bool PromptForConnectionOnOpen { get; init; } = true;

    /// <summary>Whether the user agreed to close this window despite unsaved edits or a running action.</summary>
    internal bool IsCloseConfirmed { get; private set; }

    protected virtual async Task<bool> ConfirmClose(string message) =>
        await MessageBoxHelper.ShowConfirmation("Close window", message, this) == ButtonResult.Yes;

    /// <summary>
    ///     Opens a message in a new window or in the open one, depending on <see cref="AppSettings.MessageWindow" />.
    ///     A window already showing the message is brought forward instead.
    /// </summary>
    internal void OpenMessageWindow(Message message)
    {
        if (DataContext is not MainWindowViewModel mainWindowViewModel) return;

        MessageDetailsWindowViewModel viewModel = new(loggingService: mainWindowViewModel.LoggingService,
            invalidateTopicMessages: mainWindowViewModel.InvalidateTopicMessages)
        {
            CurrentMessage = message,
            Subscription = mainWindowViewModel.CurrentSubscription,
            Queue = mainWindowViewModel.CurrentQueue,
            MessageEntityCreatedAt = mainWindowViewModel.CurrentSubscription?.CreatedAt
                ?? mainWindowViewModel.CurrentQueue?.CreatedAt
        };

        if (MessageWindows.FirstOrDefault(open => IsSameMessage(open.DataContext, viewModel)) is { } existing)
        {
            BringForward(existing);
            return;
        }

        viewModel.MessageOperationCompleted += (_, _) => mainWindowViewModel.OnMessageOperationCompleted(viewModel);

        if (mainWindowViewModel.AppSettings.MessageWindow == MessageWindowPreference.ReuseWindow &&
            MessageWindows.LastOrDefault(open =>
                open.DataContext is MessageDetailsWindowViewModel { CanBeReplaced: true }) is { } reusable)
        {
            reusable.SetMessage(viewModel, this);
            BringForward(reusable);
            return;
        }

        // Shown without an owner: an owned window would always stay above this one.
        var window = new MessageDetailsWindow { CascadeSlot = NextCascadeSlot() };
        window.SetMessage(viewModel, this);
        window.Position = GetMessageWindowPosition(window);
        window.Closed += (_, _) => MessageWindows.Remove(window);
        MessageWindows.Add(window);
        window.Show();
    }

    private void TreeFilterShortcut_KeyDown(object? sender, KeyEventArgs e)
    {
        var modifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (e.Key != Key.F || e.KeyModifiers != modifier) return;

        var filter = this.FindControl<TextBox>("TreeFilterTextBox")!;
        filter.Focus();
        filter.SelectAll();
        e.Handled = true;
    }

    private async void ExportShortcut_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.S || e.KeyModifiers != KeyModifiers.Control) return;

        e.Handled = true;
        await ExportSelectedMessages();
    }

    private async void ExportMessages_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => await ExportSelectedMessages();

    private async void ExportNativeMessages_Click(object? sender, EventArgs e) => await ExportSelectedMessages();

    private async Task ExportSelectedMessages()
    {
        var tabs = this.FindControl<TabControl>("MessageTabs")!;
        var grid = this.FindControl<DataGrid>(tabs.SelectedIndex == 1 ? "DlqMessagesGrid" : "ActiveMessagesGrid")!;
        await MessageExportHelper.Export(this, grid.SelectedItems?.OfType<Message>().ToArray() ?? []);
    }

    private async void SelectColumns_Click(object? sender, EventArgs e)
    {
        if (_viewModel != null)
            await _viewModel.SelectMessageColumns(this.FindControl<TabControl>("MessageTabs")!.SelectedIndex == 1);
    }

    private void DetachMessageColumns()
    {
        _activeColumns?.Dispose();
        _dlqColumns?.Dispose();
        _activeColumns = _dlqColumns = null;
    }

    private void MainWindow_DataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel != null)
        {
            DetachMessageColumns();
            _viewModel.TreeSelectionInvalidated -= ClearTreeSelection;
            _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        }

        _viewModel = DataContext as MainWindowViewModel;
        if (_viewModel != null)
        {
            _activeColumns = new MessageGridColumns(this.FindControl<DataGrid>("ActiveMessagesGrid")!,
                _viewModel.AppSettings, false, () => _viewModel.SelectMessageColumns(false));
            _dlqColumns = new MessageGridColumns(this.FindControl<DataGrid>("DlqMessagesGrid")!,
                _viewModel.AppSettings, true, () => _viewModel.SelectMessageColumns(true));
            _viewModel.TreeSelectionInvalidated += ClearTreeSelection;
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        }

        RefreshTreeFilterHistory();
    }

    /// <summary>
    /// macOS handles NativeMenu gestures itself. Elsewhere the menu is rendered by NativeMenuBar (or exported
    /// over DBus on Linux), which only displays gestures, so mirror them as window KeyBindings.
    /// </summary>
    private void RegisterMenuKeyBindings()
    {
        if (OperatingSystem.IsMacOS() || NativeMenu.GetMenu(this) is not { } menu) return;

        AddMenuKeyBindings(menu);
    }

    private void AddMenuKeyBindings(NativeMenu menu)
    {
        foreach (NativeMenuItemBase menuItem in menu.Items)
        {
            if (menuItem is not NativeMenuItem { IsVisible: true } item) continue;

            if (item.Menu is { } subMenu) AddMenuKeyBindings(subMenu);
            if (item.Gesture is not { } gesture) continue;

            var keyBinding = new KeyBinding { Gesture = gesture };
            keyBinding.Bind<ICommand>(KeyBinding.CommandProperty, item.GetObservable(NativeMenuItem.CommandProperty)!);
            keyBinding.Bind(
                KeyBinding.CommandParameterProperty,
                item.GetObservable(NativeMenuItem.CommandParameterProperty));
            KeyBindings.Add(keyBinding);
        }
    }

    private void ClearTreeSelection(object? sender, EventArgs e)
    {
        _isClearingSelection = true;
        try
        {
            this.FindControl<TreeView>("NamespaceTree")?.UnselectAll();
        }
        finally
        {
            _isClearingSelection = false;
        }
    }

    private void MainWindow_Opened(object? sender, EventArgs e)
    {
        if (!PromptForConnectionOnOpen) return;

        var mainWindowViewModel = DataContext as MainWindowViewModel;
        mainWindowViewModel?.ConnectionBtnPopupCommand();
    }

    private void LogBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox logBox) return;

        Dispatcher.UIThread.Post(
            () => logBox.GetTemplateDescendants().OfType<ScrollViewer>().FirstOrDefault()?.ScrollToEnd(),
            DispatcherPriority.Loaded);
    }

    private void TreeFilter_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender != e.Source) return;

        _viewModel?.RememberTreeFilter();
        e.Handled = true;
    }

    private void TreeFilter_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender == e.Source)
            _viewModel?.RememberTreeFilter();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.TreeFilterHistory))
            RefreshTreeFilterHistory();
    }

    private void RefreshTreeFilterHistory()
    {
        _treeFilterItems.Clear();
        if (_viewModel is not { TreeFilterHistory.Count: > 0 } viewModel)
        {
            _treeFilterItems.Add(new MenuItem { Header = "No recent filters", IsEnabled = false });
            return;
        }

        foreach (string filter in viewModel.TreeFilterHistory)
        {
            var item = new MenuItem { Header = filter.Replace("_", "__"), MaxWidth = 400 };
            item.Click += (_, _) =>
            {
                _treeFilterHistory.Hide();
                viewModel.SearchText = filter;
                viewModel.RememberTreeFilter();
            };
            _treeFilterItems.Add(item);
        }
    }

    private void MessagesGrid_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: Message message }) OpenMessageWindow(message);
    }

    private static void BringForward(Window window)
    {
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    private static bool IsSameMessage(object? openDataContext, MessageDetailsWindowViewModel candidate) =>
        openDataContext is MessageDetailsWindowViewModel open &&
        ReferenceEquals(open.MessageEntity, candidate.MessageEntity) &&
        open.MessageEntityCreatedAt == candidate.MessageEntityCreatedAt &&
        open.CurrentMessage?.IsDlq == candidate.CurrentMessage?.IsDlq &&
        open.CurrentMessage?.SequenceNumber == candidate.CurrentMessage?.SequenceNumber;

    /// <summary>The first cascade position without an open window; positions repeat once all are taken.</summary>
    private static int NextCascadeSlot() =>
        Enumerable.Range(0, CascadeLength)
            .Except(MessageWindows.Select(window => window.CascadeSlot))
            .DefaultIfEmpty(MessageWindows.Count % CascadeLength)
            .First();

    /// <summary>Centers a message window over this one, stepped so that several open windows do not hide each other.</summary>
    private PixelPoint GetMessageWindowPosition(MessageDetailsWindow window)
    {
        const int cascadeStep = 28;
        double offset = window.CascadeSlot * cascadeStep;
        PixelSize size = PixelSize.FromSize(new Size(window.Width, window.Height), DesktopScaling);
        PixelPoint position = Position + PixelPoint.FromPoint(
            new Point((Bounds.Width - window.Width) / 2 + offset, (Bounds.Height - window.Height) / 2 + offset),
            DesktopScaling);
        if (Screens.ScreenFromWindow(this)?.WorkingArea is not { } area) return position;

        return new PixelPoint(
            Math.Max(area.X, Math.Min(position.X, area.Right - size.Width)),
            Math.Max(area.Y, Math.Min(position.Y, area.Bottom - size.Height)));
    }

    /// <summary>Closing this window closes its message windows, so their unsaved edits and running actions need a yes.</summary>
    private async void MainWindow_Closing(object? sender, WindowClosingEventArgs e)
    {
        _viewModel?.RememberTreeFilter();
        if (IsCloseConfirmed || !MessageWindows.Any(window => window.Opener == this && window.HasPendingWork)) return;

        e.Cancel = true;
        if (_isConfirmingClose) return;

        _isConfirmingClose = true;
        try
        {
            if (!await ConfirmClose(
                    """
                    Message windows opened from this window have unsaved edits or an action in progress.
                    Closing discards the edits, and quitting during an action can leave it half done, such as a message resubmitted but not removed from the dead-letter queue.

                    Close anyway?
                    """)) return;

            IsCloseConfirmed = true;
            if (e.CloseReason == WindowCloseReason.ApplicationShutdown &&
                Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.TryShutdown();
            else
                Close();
        }
        finally
        {
            IsCloseConfirmed = false;
            _isConfirmingClose = false;
        }
    }

    private void CloseMessageWindows()
    {
        // Closing a window removes it from the list.
        foreach (MessageDetailsWindow window in MessageWindows.Where(window => window.Opener == this).ToArray())
            window.Close();
    }

    private void MessagesGrid_Tapped(object sender, TappedEventArgs e)
    {
        if (sender is not DataGrid grid) return;
        if (DataContext is not MainWindowViewModel mainWindowViewModel) return;

        if (grid.SelectedItem is Message message) mainWindowViewModel.SetSelectedMessage(message);
    }

    // TODO: catch exceptions inside the method and log to console
    private async void TreeView_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isClearingSelection) return;

        if (DataContext is not MainWindowViewModel mainWindowViewModel) return;
        if (sender is not TreeView treeView) return;

        mainWindowViewModel.ClearAllSelections();
        switch (treeView.SelectedItem)
        {
            case ServiceBusResource serviceBus:
                mainWindowViewModel.SetSelectedServiceBus(serviceBus);
                break;
            case ServiceBusEntityGroup group:
                mainWindowViewModel.SetSelectedServiceBus(group.ServiceBus);
                break;
            case ServiceBusTopic topic:
                mainWindowViewModel.SetSelectedTopic(topic);
                break;
            case ServiceBusSubscription subscription:
                mainWindowViewModel.SetSelectedSubscription(subscription);
                await mainWindowViewModel.FetchMessages();
                break;
            case ServiceBusQueue queue:
                mainWindowViewModel.SetSelectedQueue(queue);
                await mainWindowViewModel.FetchMessages();
                break;
        }
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
