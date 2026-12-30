using System.ComponentModel;
using System.Windows.Input;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace PurpleExplorer.Views;

public class MainWindow : Window
{
    private readonly MenuFlyout _treeFilterHistory;
    private readonly ObservableCollection<MenuItem> _treeFilterItems = [];

    private MainWindowViewModel? _viewModel;
    private MessageGridColumns? _activeColumns;
    private MessageGridColumns? _dlqColumns;
    private bool _isClearingSelection;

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
        Closing += (_, _) => _viewModel?.RememberTreeFilter();
        Closed += (_, _) =>
        {
            DetachMessageColumns();
            WindowHelper.OnMainWindowClosed(this);
        };
        DataContextChanged += MainWindow_DataContextChanged;
    }

    /// <summary>Whether to show the Connect dialog once the window opens; off for windows opened for a connection.</summary>
    public bool PromptForConnectionOnOpen { get; init; } = true;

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

    // TODO: catch exceptions inside the method and log to console
    private async void MessagesGrid_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not DataGrid grid) return;

        if (DataContext is not MainWindowViewModel mainWindowViewModel) return;

        if (grid.SelectedItem == null) return;

        MessageDetailsWindowViewModel viewModal = new(loggingService: mainWindowViewModel.LoggingService,
            invalidateTopicMessages: mainWindowViewModel.InvalidateTopicMessages)
        {
            CurrentMessage = grid.SelectedItem as Message,
            Subscription = mainWindowViewModel.CurrentSubscription,
            Queue = mainWindowViewModel.CurrentQueue,
            MessageEntityCreatedAt = mainWindowViewModel.CurrentSubscription?.CreatedAt
                ?? mainWindowViewModel.CurrentQueue?.CreatedAt
        };

        await ModalWindowHelper.ShowModalWindow<MessageDetailsWindow, MessageDetailsWindowViewModel>(viewModal);

        if (viewModal.MessageDeleted && viewModal.CurrentMessage is { } deletedMessage)
        {
            if (deletedMessage.IsDlq)
                mainWindowViewModel.DlqMessages.Remove(deletedMessage);
            else
                mainWindowViewModel.Messages.Remove(deletedMessage);
            mainWindowViewModel.RefreshMessageFilterResults();
            mainWindowViewModel.RefreshTabHeaders();
        }
        mainWindowViewModel.RefreshRetrievalStatuses();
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
