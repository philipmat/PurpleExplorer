using System.ComponentModel;
using System.Windows.Input;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace PurpleExplorer.Views;

public class MainWindow : Window
{
    private readonly MenuFlyout _topicFilterHistory;
    private readonly MenuFlyout _queueFilterHistory;
    private readonly ObservableCollection<MenuItem> _topicFilterItems = [];
    private readonly ObservableCollection<MenuItem> _queueFilterItems = [];

    private MainWindowViewModel? _viewModel;
    private bool _isClearingSelection;

    public MainWindow()
    {
        InitializeComponent();
        _topicFilterHistory = (MenuFlyout)this.FindControl<DropDownButton>("TopicFilterHistoryButton")!.Flyout!;
        _queueFilterHistory = (MenuFlyout)this.FindControl<DropDownButton>("QueueFilterHistoryButton")!.Flyout!;
        _topicFilterHistory.ItemsSource = _topicFilterItems;
        _queueFilterHistory.ItemsSource = _queueFilterItems;
#if DEBUG
        this.AttachDevTools();
#endif
        RegisterMenuKeyBindings();
        if (!OperatingSystem.IsMacOS()) AddHandler(KeyDownEvent, ExportShortcut_KeyDown, RoutingStrategies.Tunnel);
        Opened += MainWindow_Opened;
        Activated += (_, _) => WindowHelper.OnMainWindowActivated(this);
        Closing += (_, _) => _viewModel?.RememberTreeFilter();
        Closed += (_, _) => WindowHelper.OnMainWindowClosed(this);
        DataContextChanged += MainWindow_DataContextChanged;
    }

    /// <summary>Whether to show the Connect dialog once the window opens; off for windows opened for a connection.</summary>
    public bool PromptForConnectionOnOpen { get; init; } = true;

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

    private void MainWindow_DataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel != null)
        {
            _viewModel.TreeSelectionInvalidated -= ClearTreeSelection;
            _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        }

        _viewModel = DataContext as MainWindowViewModel;
        if (_viewModel != null)
        {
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
            this.FindControl<TreeView>("TopicsTreeView")?.UnselectAll();
            this.FindControl<TreeView>("QueuesTreeView")?.UnselectAll();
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
        PopulateTreeFilterMenu(_topicFilterHistory, _topicFilterItems);
        PopulateTreeFilterMenu(_queueFilterHistory, _queueFilterItems);
    }

    private void PopulateTreeFilterMenu(MenuFlyout menu, ObservableCollection<MenuItem> items)
    {
        items.Clear();
        if (_viewModel is not { TreeFilterHistory.Count: > 0 } viewModel)
        {
            items.Add(new MenuItem { Header = "No recent filters", IsEnabled = false });
            return;
        }

        foreach (string filter in viewModel.TreeFilterHistory)
        {
            var item = new MenuItem { Header = filter.Replace("_", "__"), MaxWidth = 400 };
            item.Click += (_, _) =>
            {
                menu.Hide();
                viewModel.SearchText = filter;
                viewModel.RememberTreeFilter();
            };
            items.Add(item);
        }
    }

    // TODO: catch exceptions inside the method and log to console
    private async void MessagesGrid_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not DataGrid grid) return;

        if (DataContext is not MainWindowViewModel mainWindowViewModel) return;

        if (grid.SelectedItem == null) return;

        MessageDetailsWindowViewModel viewModal = new(loggingService: mainWindowViewModel.LoggingService)
        {
            CurrentMessage = grid.SelectedItem as Message,
            Subscription = mainWindowViewModel.CurrentSubscription,
            Queue = mainWindowViewModel.CurrentQueue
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

        _isClearingSelection = true;
        ClearOtherSelections(treeView);
        mainWindowViewModel.ClearAllSelections();
        _isClearingSelection = false;

        object? selectedItem = treeView.SelectedItems.Count > 0 ? treeView.SelectedItems[0] : null;
        if (selectedItem is ServiceBusResource selectedServiceBus)
            mainWindowViewModel.SetSelectedServiceBus(selectedServiceBus);

        if (selectedItem is ServiceBusSubscription selectedSubscription)
        {
            mainWindowViewModel.SetSelectedSubscription(selectedSubscription);
            await mainWindowViewModel.FetchMessages();
            mainWindowViewModel.RefreshTabHeaders();
        }

        if (selectedItem is ServiceBusTopic selectedTopic) mainWindowViewModel.SetSelectedTopic(selectedTopic);

        if (selectedItem is ServiceBusQueue selectedQueue)
        {
            mainWindowViewModel.SetSelectedQueue(selectedQueue);
            await mainWindowViewModel.FetchMessages();
            mainWindowViewModel.RefreshTabHeaders();
        }
    }

    private void ClearOtherSelections(TreeView currentTreeView)
    {
        var tvQueues = this.FindControl<TreeView>("QueuesTreeView");
        var tvTopics = this.FindControl<TreeView>("TopicsTreeView");
        if (currentTreeView == tvQueues) tvTopics?.UnselectAll();

        if (currentTreeView == tvTopics) tvQueues?.UnselectAll();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
