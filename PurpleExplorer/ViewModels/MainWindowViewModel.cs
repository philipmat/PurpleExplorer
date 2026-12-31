using System.Collections;
using System.Reactive;
using System.Reflection;
using System.Text.RegularExpressions;
using DynamicData;
using MsBox.Avalonia.Enums;
using PurpleExplorer.Services;
using Message = PurpleExplorer.Models.Message;

namespace PurpleExplorer.ViewModels;

public class MainWindowViewModel : ViewModelBase
{
    private const string DefaultTitle = "PurpleExplorer - cross-platform Azure Service Bus explorer";

    private const int RetrieveAllWarningThreshold = 1_000;

    private readonly IAppState _appState;
    private readonly IQueueHelper _queueHelper;
    private readonly ITopicHelper _topicHelper;
#pragma warning disable CS0169 // Field is never used
    private MessageCollection? _currentMessageCollection;
#pragma warning restore CS0169 // Field is never used
    private bool _isRegex;
    private bool _showDlqOnly;
    private bool _showEntriesWithMessages;
    private string? _searchText;

    public MainWindowViewModel()
    {
        // Each window keeps its own log, so it only shows activity for the namespaces in that window.
        LoggingService = new LoggingService();
        _topicHelper = Locator.Current.GetService<ITopicHelper>()!;
        _queueHelper = Locator.Current.GetService<IQueueHelper>()!;
        _appState = Locator.Current.GetService<IAppState>()!;
        TrimTreeFilterHistory();

        Messages = [];
        DlqMessages = [];
        ConnectedServiceBuses = [];
        FilteredServiceBuses = [];
        ConnectedServiceBuses.CollectionChanged += (_, _) =>
        {
            FilterTree();
            this.RaisePropertyChanged(nameof(Title));
        };

        // The busy overlay blocks the toolbar, but not the native menu or keyboard shortcuts.
        IObservable<bool> canExecuteWhenIdle = this.WhenAnyValue(x => x.IsBusy).Select(isBusy => !isBusy);
        IObservable<bool> canExecuteQueueLevelAction = this.WhenAnyValue(
            x => x.CurrentSubscription,
            x => x.CurrentQueue,
            x => x.IsBusy,
            (subscription, queue, isBusy) => (subscription != null || queue != null) && !isBusy
        );
        IObservable<bool> canExecuteTopicAction = this.WhenAnyValue(
            x => x.SelectedTopic,
            x => x.IsBusy,
            (topic, isBusy) => topic != null && !isBusy);

        ConnectCommand = ReactiveCommand.CreateFromTask(ConnectionBtnPopupCommand, canExecuteWhenIdle);
        RefreshCommand = ReactiveCommand.CreateFromTask(
            Refresh,
            this.WhenAnyValue(
                x => x.SelectedServiceBusConnection,
                x => x.IsBusy,
                (connection, isBusy) => connection != null && !isBusy));
        ToggleShowDlqOnlyCommand = ReactiveCommand.Create(() => { ShowDlqOnly = !ShowDlqOnly; });
        ToggleEntriesWithMessagesCommand = ReactiveCommand.CreateFromTask(ToggleMessageFilter);
        CreateSubscriptionCommand = ReactiveCommand.CreateFromTask(CreateSubscription, canExecuteTopicAction);
        DeleteSubscriptionCommand = ReactiveCommand.CreateFromTask(DeleteSubscription, canExecuteTopicAction);
        AddMessageCommand = ReactiveCommand.CreateFromTask(AddMessage, canExecuteQueueLevelAction);
        RetrieveAllMessagesCommand = ReactiveCommand.CreateFromTask<int>(
            tabIndex => RetrieveAllMessages(tabIndex == 1),
            canExecuteQueueLevelAction);
        PurgeMessagesCommand = ReactiveCommand.CreateFromTask<IList?>(
            selectedItems => PurgeMessages(selectedItems, false),
            canExecuteQueueLevelAction);
        PurgeDeadLetterMessagesCommand = ReactiveCommand.CreateFromTask<IList?>(
            selectedItems => PurgeMessages(selectedItems, true),
            canExecuteQueueLevelAction);
        TransferDeadLetterMessagesCommand =
            ReactiveCommand.CreateFromTask<IList?>(TransferDeadletterMessages, canExecuteQueueLevelAction);

        RefreshTabHeaders();

        AppVersionText = AppVersion?.ToString(3);
        LoggingService.Log($"PurpleExplorer v{AppVersionText}");
    }


    public ObservableCollection<Message> Messages { get; }
    public ObservableCollection<Message> DlqMessages { get; }
    private ObservableCollection<ServiceBusResource> ConnectedServiceBuses { get; }
    public ObservableCollection<ServiceBusResource> FilteredServiceBuses { get; }

    /// <summary>The names of the namespaces in this window, or the app name while nothing is connected.</summary>
    public string Title
    {
        get
        {
            string title = ConnectedServiceBuses.Count > 0
                ? string.Join(", ", ConnectedServiceBuses.Select(resource => resource.Name))
                : DefaultTitle;
            return IsDemoMode ? $"{title} (demo mode)" : title;
        }
    }

    /// <summary>Set when the app runs with <c>--demo</c>; carried over to windows opened from this one.</summary>
    public bool IsDemoMode { get; init; }

    public bool HasConnections => ConnectedServiceBuses.Count > 0;

    public bool IsBusy
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string MessagesRetrievalStatus => RetrievalStatus(false);
    public string DlqRetrievalStatus => RetrievalStatus(true);

    public string? MessagesTabHeader
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? DlqTabHeader
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? SearchText
    {
        get => _searchText;
        set
        {
            this.RaiseAndSetIfChanged(ref _searchText, value);
            FilterTree();
        }
    }

    public IReadOnlyList<string> TreeFilterHistory => _appState.TreeFilterHistory;

    public bool IsRegex
    {
        get => _isRegex;
        set
        {
            this.RaiseAndSetIfChanged(ref _isRegex, value);
            FilterTree();
        }
    }

    public bool ShowDlqOnly
    {
        get => _showDlqOnly;
        set
        {
            this.RaiseAndSetIfChanged(ref _showDlqOnly, value);
            FilterTree();
        }
    }

    public bool ShowEntriesWithMessages => _showEntriesWithMessages;

    public ServiceBusSubscription? CurrentSubscription
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ServiceBusTopic? SelectedTopic
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    private ServiceBusTopic? CurrentTopic => SelectedTopic ?? CurrentSubscription?.Topic;

    private ServiceBusConnectionString? SelectedServiceBusConnection
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public Message? CurrentMessage
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ServiceBusQueue? CurrentQueue
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public double TopicListWidth
    {
        get => _appState.AppSettings.TopicListWidth;
        set
        {
            _appState.AppSettings.TopicListWidth = value;
            this.RaisePropertyChanged();
        }
    }

    private MessageCollection? CurrentMessageCollection
    {
        get
        {
            if (CurrentSubscription != null)
                return CurrentSubscription;
            return CurrentQueue ?? null;
        }
    }

    /// <summary>The window its dialogs belong to; the active window may be a message window instead.</summary>
    private MainWindow? OwnWindow => WindowHelper.FindWindow(this);

    private Version? AppVersion => Assembly.GetExecutingAssembly().GetName().Version;
    public string? AppVersionText { get; set; }
    public AppSettings AppSettings => _appState.AppSettings;
    public ILoggingService LoggingService { get; }
    private AppViewModel AppViewModel => Locator.Current.GetService<AppViewModel>() ?? new AppViewModel(_appState);

    public ReactiveCommand<Unit, Unit> ConnectCommand { get; }
    public ReactiveCommand<Unit, Unit> RefreshCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleShowDlqOnlyCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleEntriesWithMessagesCommand { get; }
    public ReactiveCommand<Unit, Unit> CreateSubscriptionCommand { get; }
    public ReactiveCommand<Unit, Unit> DeleteSubscriptionCommand { get; }
    public ReactiveCommand<Unit, Unit> AddMessageCommand { get; }
    public ReactiveCommand<int, Unit> RetrieveAllMessagesCommand { get; }
    public ReactiveCommand<IList?, Unit> PurgeMessagesCommand { get; }
    public ReactiveCommand<IList?, Unit> PurgeDeadLetterMessagesCommand { get; }
    public ReactiveCommand<IList?, Unit> TransferDeadLetterMessagesCommand { get; }

    public event EventHandler? TreeSelectionInvalidated;

    // TODO: catch exceptions inside the method and log to console
    public async Task ConnectionBtnPopupCommand()
    {
        var viewModel = new ConnectionStringWindowViewModel();

        ConnectionStringWindowViewModel? returnedViewModel =
            await ModalWindowHelper.ShowModalWindow<ConnectionStringWindow, ConnectionStringWindowViewModel>(
                viewModel);
        if (returnedViewModel == null) return;

        if (returnedViewModel.Cancel) return;

        if (string.IsNullOrEmpty(returnedViewModel.ConnectionString)) return;

        var connectionString = new ServiceBusConnectionString
        {
            ConnectionString = returnedViewModel.ConnectionString,
            UseManagedIdentity = returnedViewModel.UseManagedIdentity
        };

        if (WindowHelper.MainWindowViewModels.FirstOrDefault(candidate => candidate.IsConnectedTo(connectionString))
            is { } existing)
        {
            if (existing == this)
            {
                await MessageBoxHelper.ShowMessage("Duplicate connection", "This connection is already open.", OwnWindow);
                return;
            }

            WindowHelper.FindWindow(existing)?.Activate();
            existing.LoggingService.Log("This connection is already open in this window.");
            return;
        }

        if (!_appState.AppSettings.OpenConnectionsInSeparateWindows || !HasConnections)
        {
            await Connect(connectionString);
            return;
        }

        var windowViewModel = new MainWindowViewModel { IsDemoMode = IsDemoMode };
        MainWindow window = WindowHelper.OpenMainWindow(windowViewModel, false);
        if (!await windowViewModel.Connect(connectionString)) window.Close();
    }

    public bool IsConnectedTo(ServiceBusConnectionString connectionString) =>
        ConnectedServiceBuses.Any(x =>
            x.ConnectionString is { } existing &&
            existing.ConnectionString == connectionString.ConnectionString &&
            existing.UseManagedIdentity == connectionString.UseManagedIdentity);

    /// <returns>Whether the namespace was added to this window.</returns>
    public async Task<bool> Connect(ServiceBusConnectionString connectionString)
    {
        try
        {
            IsBusy = true;
            NamespaceProperties namespaceInfo = await _topicHelper.GetNamespaceInfo(connectionString);
            LoggingService.Log($"Connecting to {namespaceInfo.Name}...");

            IList<ServiceBusTopic> topics = await _topicHelper.GetTopicsAndSubscriptions(connectionString);
            IList<ServiceBusQueue> queues = await _queueHelper.GetQueues(connectionString);

            var serviceBusResource = new ServiceBusResource
            {
                Name = namespaceInfo.Name,
                CreatedTime = namespaceInfo.CreatedTime,
                ConnectionString = connectionString
            };

            serviceBusResource.AddQueues([.. queues]);
            serviceBusResource.AddTopics([.. topics]);
            ConnectedServiceBuses.Add(serviceBusResource);
            LoggingService.Log($"Connected to Service Bus: {namespaceInfo.Name}");
            return true;
        }
        catch (Exception ex)
        {
            string message = ex.GetBaseException() switch
            {
                ArgumentException => "The connection string is invalid.",
                UnauthorizedAccessException =>
                    "Service Bus denied access. Check the connection credentials and permissions.",
                Exception cause => $"Unable to load Service Bus resources. {cause.Message}"
            };
            LoggingService.Log($"Connection failed: {message}");
            await MessageBoxHelper.ShowError(message, OwnWindow);
        }
        finally
        {
            IsBusy = false;
            RefreshTabHeaders();
        }

        return false;
    }

    public void RefreshTabHeaders()
    {
        if (CurrentMessageCollection != null)
        {
            MessagesTabHeader = $"Messages ({CurrentMessageCollection.MessageCount})";
            DlqTabHeader = $"Dead-letter ({CurrentMessageCollection.DlqCount})";
        }
        else
        {
            MessagesTabHeader = "Messages";
            DlqTabHeader = "Dead-letter";
        }
    }

    public void RefreshMessageFilterResults()
    {
        if ((ShowEntriesWithMessages || ShowDlqOnly) &&
            SelectedServiceBusConnection is { } connection && FindConnectedServiceBus(connection) is { } resource)
            FilterServiceBus(resource);
    }

    /// <summary>
    ///     Brings this window up to date after an action in a message window. By then another entity may be selected,
    ///     or the list reloaded with new instances of the same messages.
    /// </summary>
    public void OnMessageOperationCompleted(MessageDetailsWindowViewModel details)
    {
        if (details is { MessageDeleted: true, CurrentMessage: { } message, MessageEntity: { } entity } &&
            ReferenceEquals(entity, CurrentMessageCollection) && entity.CreatedAt == details.MessageEntityCreatedAt)
        {
            ObservableCollection<Message> visibleMessages = message.IsDlq ? DlqMessages : Messages;
            if (visibleMessages.FirstOrDefault(item => item.SequenceNumber == message.SequenceNumber) is { } removed)
            {
                visibleMessages.Remove(removed);
                if (CurrentMessage == removed) CurrentMessage = null;
            }
        }

        // The message may belong to a namespace other than the selected one.
        if (ShowEntriesWithMessages || ShowDlqOnly) FilterTree();
        RefreshTabHeaders();
        RefreshRetrievalStatuses();
    }

    private async Task AddMessage()
    {
        var viewModal = new AddMessageWindowViewModal();

        AddMessageWindowViewModal? returnedViewModal =
            await ModalWindowHelper.ShowModalWindow<AddMessageWindow, AddMessageWindowViewModal>(viewModal);

        if (returnedViewModal == null) return;

        if (returnedViewModal.Cancel) return;

        string? messageText = returnedViewModal.Message?.Trim();
        if (string.IsNullOrEmpty(messageText)) return;

        var message = new ServiceBusMessage(messageText);
        foreach (ApplicationProperty prop in returnedViewModal.ApplicationProperties)
            if (!string.IsNullOrWhiteSpace(prop.Key))
                message.ApplicationProperties[prop.Key] = prop.Value;

        try
        {
            IsBusy = true;
            LoggingService.Log("Sending message...");
            if (CurrentTopic != null)
            {
                ServiceBusConnectionString? connectionString = CurrentTopic.ServiceBus?.ConnectionString;
                if (connectionString != null)
                {
                    InvalidateTopicMessages(connectionString, CurrentTopic.Name);
                    await _topicHelper.SendMessage(connectionString, CurrentTopic.Name, message);
                }
            }

            if (CurrentQueue != null)
            {
                ServiceBusConnectionString? connectionString = CurrentQueue.ServiceBus?.ConnectionString;
                if (connectionString != null)
                {
                    CurrentQueue.InvalidateMessages(false);
                    await _queueHelper.SendMessage(connectionString, CurrentQueue.Name, message);
                }
            }

            LoggingService.Log("Message sent");
        }
        catch (Exception ex)
        {
            LoggingService.Log($"Error sending message: {ex.Message}");
            await MessageBoxHelper.ShowError($"Could not send the message: {ex.Message}", OwnWindow);
        }
        finally
        {
            IsBusy = false;
            RefreshRetrievalStatuses();
        }
    }

    public void InvalidateTopicMessages(ServiceBusConnectionString connection, string topicName)
    {
        ServiceBusTopic? topic = FindConnectedServiceBus(connection)?.Topics
            .FirstOrDefault(item => item.Name == topicName);
        if (topic == null) return;

        foreach (ServiceBusSubscription subscription in topic.Subscriptions)
            subscription.InvalidateMessages(false);
    }

    private static string DescribeMessageSelection(int count) => count switch
    {
        0 => "ALL the messages",
        1 => "the selected message",
        _ => $"the {count} selected messages"
    };

    private async Task TransferDeadletterMessages(IList? selectedItems)
    {
        // Snapshot before showing the dialog: grid selection changes as rows are removed.
        List<Message> selectedMessages = selectedItems?.Cast<Message>().ToList() ?? [];
        ServiceBusQueue? queue = CurrentQueue;
        ServiceBusSubscription? subscription = CurrentSubscription;
        ServiceBusTopic? topic = CurrentTopic;
        ServiceBusConnectionString? connectionString = queue?.ServiceBus?.ConnectionString
                                                       ?? subscription?.Topic?.ServiceBus?.ConnectionString;
        if (connectionString == null || (queue == null && (subscription == null || topic == null))) return;

        if (selectedMessages.Any(message => !DlqMessages.Contains(message))) return;
        MessageCollection source = queue as MessageCollection ?? subscription!;
        DateTimeOffset expectedCreatedAt = source.CreatedAt;
        string transferTo = queue != null ? queue.Name : $"{topic!.Name}/{subscription!.Name}";
        var dlqPath = $"{transferTo}/$DeadLetterQueue";
        string transferScope = DescribeMessageSelection(selectedMessages.Count);
        string selectionWarning = selectedMessages.Count > 0
            ? "\nFinding selected messages can increase the delivery count of other DLQ messages."
            : string.Empty;
        ButtonResult buttonResult = await ConfirmMessageOperation(
            "Transferring messages from DLQ",
            $"Are you sure you would like to transfer {transferScope} on {dlqPath} back to {transferTo}?{selectionWarning}");

        if (buttonResult != ButtonResult.Yes) return;

        // A resource change while confirming must not transfer messages from another DLQ.
        if (queue != CurrentQueue || subscription != CurrentSubscription || topic != CurrentTopic ||
            source.CreatedAt != expectedCreatedAt) return;

        long transferCount = 0;
        try
        {
            IsBusy = true;
            if (queue != null)
                queue.InvalidateMessages(false);
            else
                InvalidateTopicMessages(connectionString, topic!.Name);

            LoggingService.Log($"Transferring {transferScope} in {dlqPath}... (might take some time)");
            if (selectedMessages.Count > 0)
                await source.RunExclusive(async () =>
                {
                    foreach (Message message in selectedMessages)
                    {
                        if (queue != null)
                            await _queueHelper.ResubmitDlqMessage(connectionString, queue.Name, message, expectedCreatedAt);
                        else
                            await _topicHelper.ResubmitDlqMessage(
                                connectionString,
                                topic!.Name,
                                subscription!.Name,
                                message,
                                expectedCreatedAt);

                        transferCount++;
                        source.RemoveConfirmedMessage(message, expectedCreatedAt);
                        DlqMessages.Remove(message);
                        if (CurrentMessage == message) CurrentMessage = null;
                        RefreshTabHeaders();
                    }
                });
            else
            {
                source.InvalidateMessages(true);
                await source.RunExclusive(async () => transferCount = queue != null
                    ? await _queueHelper.TransferDlqMessages(connectionString, queue.Name)
                    : await _topicHelper.TransferDlqMessages(connectionString, topic!.Name, subscription!.Name));
                source.ClearDlqMessages();
                if (queue == CurrentQueue && subscription == CurrentSubscription)
                {
                    DlqMessages.Clear();
                    CurrentMessage = null;
                    await FetchMessages(force: true);
                }
            }

            LoggingService.Log($"Transferred {transferCount} messages in {dlqPath}");
        }
        catch (Exception ex)
        {
            source.InvalidateMessages(true);
            LoggingService.Log(
                $"Error transferring messages in {dlqPath} after {transferCount} confirmed transfers: {ex.Message}");
            await MessageBoxHelper.ShowError($"Could not finish transferring DLQ messages: {ex.Message}", OwnWindow);
        }
        finally
        {
            FinishMessageOperation();
        }
    }

    protected virtual Task<ButtonResult> ConfirmMessageOperation(string title, string message) =>
        MessageBoxHelper.ShowConfirmation(title, message, OwnWindow);

    private async Task PurgeMessages(IList? selectedItems, bool isDlq)
    {
        if (selectedItems == null) return;

        ObservableCollection<Message> visibleMessages = isDlq ? DlqMessages : Messages;
        Message[] selectedMessages = [.. selectedItems.Cast<Message>()];
        if (selectedMessages.Any(message => !visibleMessages.Contains(message))) return;

        ServiceBusQueue? queue = CurrentQueue;
        ServiceBusSubscription? subscription = CurrentSubscription;
        ServiceBusTopic? topic = subscription?.Topic;
        ServiceBusConnectionString? connectionString = queue?.ServiceBus?.ConnectionString
                                                       ?? topic?.ServiceBus?.ConnectionString;
        if (connectionString == null || (queue == null && (subscription == null || topic == null))) return;

        MessageCollection messageCollection = queue as MessageCollection ?? subscription!;
        DateTimeOffset expectedCreatedAt = messageCollection.CreatedAt;
        string purgingPath = queue != null ? queue.Name : $"{topic!.Name}/{subscription!.Name}";
        if (isDlq) purgingPath += "/$DeadLetterQueue";

        string purgeScope = DescribeMessageSelection(selectedMessages.Length);
        string selectionWarning = selectedMessages.Length > 0
            ? "\nFinding selected messages can increase the delivery count of other messages."
            : string.Empty;
        ButtonResult buttonResult = await ConfirmMessageOperation(
            $"Purging messages from {purgingPath}",
            $"Are you sure you would like to purge {purgeScope} from {purgingPath}?{selectionWarning}");

        if (buttonResult != ButtonResult.Yes || queue != CurrentQueue || subscription != CurrentSubscription ||
            messageCollection.CreatedAt != expectedCreatedAt) return;

        long purgedCount = 0;
        try
        {
            IsBusy = true;
            LoggingService.Log($"Purging {purgeScope} in {purgingPath}... (might take some time)");
            if (selectedMessages.Length > 0)
            {
                Dictionary<long, Message> messagesBySequenceNumber =
                    selectedMessages.ToDictionary(message => message.SequenceNumber);

                void OnMessagePurged(long sequenceNumber)
                {
                    purgedCount++;
                    Message message = messagesBySequenceNumber[sequenceNumber];
                    messageCollection.RemoveConfirmedMessage(message, expectedCreatedAt);
                    visibleMessages.Remove(message);
                    if (CurrentMessage == message) CurrentMessage = null;
                }

                await messageCollection.RunExclusive(() => queue != null
                    ? _queueHelper.PurgeSelectedMessages(
                        connectionString,
                        queue.Name,
                        isDlq,
                        messagesBySequenceNumber.Keys,
                        OnMessagePurged,
                        expectedCreatedAt)
                    : _topicHelper.PurgeSelectedMessages(
                        connectionString,
                        topic!.Name,
                        subscription!.Name,
                        isDlq,
                        messagesBySequenceNumber.Keys,
                        OnMessagePurged,
                        expectedCreatedAt));

                if (purgedCount != selectedMessages.Length)
                    throw new InvalidOperationException(
                        $"Purged {purgedCount} of {selectedMessages.Length} selected messages. Refresh the messages and try again.");
            }
            else
            {
                messageCollection.InvalidateMessages(isDlq);
                await messageCollection.RunExclusive(async () => purgedCount = queue != null
                    ? await _queueHelper.PurgeMessages(connectionString, queue.Name, isDlq)
                    : await _topicHelper.PurgeMessages(connectionString, topic!.Name, subscription!.Name, isDlq));

                // A receive can return empty while deferred or locked messages remain peekable.
                messageCollection.GetMessageSnapshot(isDlq).Clear();
                if (ReferenceEquals(messageCollection, CurrentMessageCollection))
                {
                    visibleMessages.Clear();
                    CurrentMessage = null;
                    await FetchMessages(force: true, targetIsDlq: isDlq);
                }
            }

            LoggingService.Log($"Purged {purgedCount} messages in {purgingPath}");
        }
        catch (Exception ex)
        {
            messageCollection.InvalidateMessages(isDlq);
            LoggingService.Log(
                $"Error purging messages in {purgingPath} after {purgedCount} confirmed removals: {ex.Message}");
            await MessageBoxHelper.ShowError($"Could not finish purging messages: {ex.Message}", OwnWindow);
        }
        finally
        {
            FinishMessageOperation();
        }
    }

    private async Task CreateSubscription()
    {
        if (SelectedTopic is not { ServiceBus.ConnectionString: { } connection } topic)
            return;

        AppSettings settings = _appState.AppSettings;
        string? name = await SubscriptionDialog.PromptForName(
            topic.Name,
            settings.NewSubscriptionPrefix,
            settings.NewSubscriptionSuffix);
        if (name != null)
            await ChangeSubscription(connection, topic.Name, name, "create", _topicHelper.CreateSubscription);
    }

    private async Task DeleteSubscription()
    {
        if (SelectedTopic is not { ServiceBus.ConnectionString: { } connection } topic)
            return;

        ServiceBusResource? resource = FindConnectedServiceBus(connection);
        ServiceBusTopic? sourceTopic = resource?.Topics.FirstOrDefault(item => item.Name == topic.Name);
        if (resource == null || sourceTopic == null) return;

        if (sourceTopic.Subscriptions.Count == 0)
        {
            await MessageBoxHelper.ShowMessage("Delete subscription", $"'{topic.Name}' has no subscriptions.", OwnWindow);
            return;
        }

        string[] names = sourceTopic.Subscriptions
            .Select(item => item.Name)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        string? name = await SubscriptionDialog.ChooseSubscription(topic.Name, names);
        if (name == null) return;

        AppSettings settings = _appState.AppSettings;
        bool matchesNamingSettings = name.StartsWith(settings.NewSubscriptionPrefix, StringComparison.Ordinal) &&
                                     name.EndsWith(settings.NewSubscriptionSuffix, StringComparison.Ordinal);
        if (!matchesNamingSettings &&
            !await SubscriptionDialog.ConfirmDeletion(resource.Name ?? "Service Bus", topic.Name, name)) return;

        await ChangeSubscription(connection, topic.Name, name, "delete", _topicHelper.DeleteSubscription);
    }

    private async Task ChangeSubscription(
        ServiceBusConnectionString connection,
        string topicName,
        string subscriptionName,
        string action,
        Func<ServiceBusConnectionString, string, string, Task> change)
    {
        var changed = false;
        try
        {
            IsBusy = true;
            await change(connection, topicName, subscriptionName);
            changed = true;
            LoggingService.Log($"Completed {action} for subscription '{subscriptionName}' on topic '{topicName}'.");

            ServiceBusResource? resource = FindConnectedServiceBus(connection);
            ServiceBusTopic? topic = resource?.Topics.FirstOrDefault(item => item.Name == topicName);
            if (resource == null || topic == null) return;

            ServiceBusTopic updated = await _topicHelper.GetTopic(connection, topicName, true);
            UpdateTreeItems(topic.Subscriptions, updated.Subscriptions, item => item.Name, UpdateRuntimeInfo);
            FilterServiceBus(resource);
            RefreshTabHeaders();
        }
        catch (Exception ex)
        {
            string message = changed
                ? $"The subscription change succeeded, but the subscription list could not be refreshed. {ex.Message}"
                : $"Could not {action} subscription '{subscriptionName}' on topic '{topicName}'. {ex.Message}";
            LoggingService.Log(message);
            await MessageBoxHelper.ShowError(message, OwnWindow);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private ServiceBusResource? FindConnectedServiceBus(ServiceBusConnectionString connection)
        => ConnectedServiceBuses.FirstOrDefault(resource => ReferenceEquals(resource.ConnectionString, connection));

    private async Task ToggleMessageFilter()
    {
        bool enableFilter = !ShowEntriesWithMessages;
        if (enableFilter && (!string.IsNullOrEmpty(SearchText) || ShowDlqOnly))
        {
            bool? clearFilters = await MessageBoxHelper.ConfirmClearingTreeFilters();
            if (clearFilters == null) return;
            if (clearFilters.Value)
            {
                this.RaiseAndSetIfChanged(ref _searchText, null, nameof(SearchText));
                this.RaiseAndSetIfChanged(ref _isRegex, false, nameof(IsRegex));
                this.RaiseAndSetIfChanged(ref _showDlqOnly, false, nameof(ShowDlqOnly));
            }
        }

        this.RaiseAndSetIfChanged(ref _showEntriesWithMessages, enableFilter, nameof(ShowEntriesWithMessages));
        FilterTree();
    }

    private void FilterTree()
    {
        foreach (ServiceBusResource serviceBusResource in ConnectedServiceBuses)
            FilterServiceBus(serviceBusResource);
    }

    private void FilterServiceBus(ServiceBusResource serviceBusResource)
    {
        ServiceBusResource? visibleResource = FilteredServiceBuses.FirstOrDefault(resource
            => ReferenceEquals(resource.ConnectionString, serviceBusResource.ConnectionString));
        ServiceBusResource filteredResource = visibleResource ?? new ServiceBusResource
        {
            Name = serviceBusResource.Name,
            CreatedTime = serviceBusResource.CreatedTime,
            ConnectionString = serviceBusResource.ConnectionString
        };
        bool resourceMatches = serviceBusResource.Name != null && Matches(serviceBusResource.Name);

        // Reuse tree items to preserve selection and expansion, updating their parent references for the filtered tree.
        List<ServiceBusTopic> visibleTopics = BuildVisibleTopics(serviceBusResource, filteredResource, resourceMatches);
        List<ServiceBusQueue> visibleQueues = BuildVisibleQueues(serviceBusResource, filteredResource, resourceMatches);

        UpdateTreeItems(filteredResource.Topics, visibleTopics, item => item.Name);
        UpdateTreeItems(filteredResource.Queues, visibleQueues, item => item.Name);
        filteredResource.UpdateEntityCounts(serviceBusResource.Queues.Count, serviceBusResource.Topics.Count);

        bool isVisible = visibleTopics.Count > 0 || visibleQueues.Count > 0 ||
                         (resourceMatches && !ShowDlqOnly && !ShowEntriesWithMessages);
        SetTreeResourceVisibility(filteredResource, visibleResource != null, isVisible);

        ValidateCurrentSelection(serviceBusResource, filteredResource, isVisible);
    }

    private List<ServiceBusTopic> BuildVisibleTopics(
        ServiceBusResource serviceBusResource, ServiceBusResource filteredResource, bool resourceMatches)
    {
        var visibleTopics = new List<ServiceBusTopic>();

        foreach (ServiceBusTopic topic in serviceBusResource.Topics)
        {
            bool topicMatches = resourceMatches || Matches(topic.Name);
            List<ServiceBusSubscription> visibleSubscriptions = topic.Subscriptions
                .Where(subscription => (topicMatches || Matches(subscription.Name)) &&
                                       (!ShowDlqOnly || subscription.DlqCount > 0))
                .ToList();
            if (visibleSubscriptions.Count == 0 && (!topicMatches || ShowDlqOnly)) continue;

            if (ShowEntriesWithMessages &&
                !topic.Subscriptions.Any(subscription => subscription.MessageCount > 0)) continue;

            ServiceBusTopic filteredTopic = filteredResource.Topics.FirstOrDefault(item => item.Name == topic.Name)
                                            ?? new ServiceBusTopic { Name = topic.Name, ServiceBus = filteredResource };
            foreach (ServiceBusSubscription subscription in visibleSubscriptions)
                subscription.Topic = filteredTopic;

            UpdateTreeItems(filteredTopic.Subscriptions, visibleSubscriptions, item => item.Name);
            visibleTopics.Add(filteredTopic);
        }

        return visibleTopics;
    }

    private List<ServiceBusQueue> BuildVisibleQueues(
        ServiceBusResource serviceBusResource, ServiceBusResource filteredResource, bool resourceMatches)
    {
        List<ServiceBusQueue> visibleQueues = serviceBusResource.Queues
            .Where(queue => (resourceMatches || Matches(queue.Name)) &&
                            (!ShowDlqOnly || queue.DlqCount > 0) &&
                            (!ShowEntriesWithMessages || queue.MessageCount > 0))
            .ToList();
        foreach (ServiceBusQueue queue in visibleQueues)
            queue.ServiceBus = filteredResource;

        return visibleQueues;
    }

    private void ValidateCurrentSelection(
        ServiceBusResource serviceBusResource, ServiceBusResource filteredResource, bool isVisible)
    {
        if (ReferenceEquals(serviceBusResource.ConnectionString, SelectedServiceBusConnection) &&
            (!isVisible ||
             (CurrentQueue != null && !filteredResource.Queues.Contains(CurrentQueue)) ||
             (CurrentTopic != null && !filteredResource.Topics.Contains(CurrentTopic)) ||
             (CurrentSubscription != null && CurrentTopic?.Subscriptions.Contains(CurrentSubscription) != true)))
        {
            ClearAllSelections();
            TreeSelectionInvalidated?.Invoke(this, EventArgs.Empty);
        }
    }

    private void SetTreeResourceVisibility(
        ServiceBusResource resource,
        bool wasVisible,
        bool isVisible)
    {
        if (wasVisible == isVisible) return;

        if (!isVisible)
        {
            FilteredServiceBuses.Remove(resource);
            return;
        }

        int resourceIndex = ConnectedServiceBuses.IndexOf(resource);
        var insertIndex = 0;
        while (insertIndex < FilteredServiceBuses.Count &&
               ConnectedServiceBuses.IndexOf(FilteredServiceBuses[insertIndex]) < resourceIndex)
            insertIndex++;
        FilteredServiceBuses.Insert(insertIndex, resource);
    }

    // Keep existing tree items so Avalonia can retain their selection and expansion state.
    private static void UpdateTreeItems<T>(
        ObservableCollection<T> items,
        IList<T> updatedItems,
        Func<T, string> name,
        Action<T, T>? update = null)
        where T : class
    {
        HashSet<string> updatedNames = updatedItems.Select(name).ToHashSet();
        for (int index = items.Count - 1; index >= 0; index--)
            if (!updatedNames.Contains(name(items[index])))
                items.RemoveAt(index);

        Dictionary<string, T> existingItems = items.ToDictionary(name);
        for (var index = 0; index < updatedItems.Count; index++)
        {
            T updatedItem = updatedItems[index];
            if (!existingItems.TryGetValue(name(updatedItem), out T? existingItem))
            {
                items.Insert(index, updatedItem);
                continue;
            }

            update?.Invoke(existingItem, updatedItem);
            if (!ReferenceEquals(items[index], existingItem))
                items.Move(items.IndexOf(existingItem), index);
        }
    }

    private void UpdateRuntimeInfo(MessageCollection target, MessageCollection source)
    {
        if (target.CreatedAt != source.CreatedAt && ReferenceEquals(target, CurrentMessageCollection))
        {
            Messages.Clear();
            DlqMessages.Clear();
            CurrentMessage = null;
        }

        target.UpdateRuntimeInfo(source);
    }

    private bool Matches(string text)
    {
        if (string.IsNullOrEmpty(SearchText)) return true;

        if (!IsRegex) return text.Contains(SearchText, StringComparison.OrdinalIgnoreCase);

        try
        {
            return Regex.IsMatch(text, SearchText, RegexOptions.IgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private async Task Refresh()
    {
        ServiceBusConnectionString? connection = SelectedServiceBusConnection;
        if (connection == null) return;

        ServiceBusResource? serviceBusResource = FindConnectedServiceBus(connection);
        if (serviceBusResource == null) return;

        try
        {
            IsBusy = true;
            LoggingService.Log($"Refreshing Service Bus: {serviceBusResource.Name}...");
            MessageCollection? selected = CurrentMessageCollection;
            IList<ServiceBusTopic> topics;
            IList<ServiceBusQueue> queues;
            try
            {
                topics = await _topicHelper.GetTopicsAndSubscriptions(connection);
                queues = await _queueHelper.GetQueues(connection);
            }
            catch (Exception ex)
            {
                LoggingService.Log($"Service Bus refresh failed: {ex.Message}");
                if (selected != null && ReferenceEquals(selected, CurrentMessageCollection))
                {
                    selected.GetMessageSnapshot(false).MarkRefreshFailed();
                    selected.GetMessageSnapshot(true).MarkRefreshFailed();
                    RefreshRetrievalStatuses();
                }
                return;
            }

            UpdateTreeItems(
                serviceBusResource.Topics,
                topics,
                topic => topic.Name,
                (existing, updated) =>
                    UpdateTreeItems(
                        existing.Subscriptions,
                        updated.Subscriptions,
                        item => item.Name,
                        UpdateRuntimeInfo));
            UpdateTreeItems(serviceBusResource.Queues, queues, queue => queue.Name, UpdateRuntimeInfo);
            FilterServiceBus(serviceBusResource);
            if (ReferenceEquals(connection, SelectedServiceBusConnection) && CurrentMessageCollection != null)
                await FetchMessages(force: true);

            RefreshTabHeaders();
            LoggingService.Log($"Refreshed Service Bus: {serviceBusResource.Name}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void RefreshRetrievalStatuses()
    {
        this.RaisePropertyChanged(nameof(MessagesRetrievalStatus));
        this.RaisePropertyChanged(nameof(DlqRetrievalStatus));
    }

    private string RetrievalStatus(bool isDlq)
    {
        if (CurrentMessageCollection is not { } entity) return string.Empty;
        MessageSnapshot snapshot = entity.GetMessageSnapshot(isDlq);
        if (snapshot.UpdatedAt is not { } updated)
            return snapshot.Failed ? "Retrieval failed" : "Not retrieved";
        string failure = snapshot.Failed ? " · Last retrieval failed" : snapshot.Invalid ? " · Refresh needed" : "";
        return $"{snapshot.Messages.Count:N0} loaded · {(snapshot.RetrieveAll ? "All" : "Limited")} · Updated {updated.LocalDateTime:G}{failure}";
    }

    public Task FetchMessages() => FetchMessages(force: false);

    private Task RetrieveAllMessages(bool isDlq) => FetchMessages(force: true, targetIsDlq: isDlq, retrieveAll: true);

    private async Task FetchMessages(bool force, bool? targetIsDlq = null, bool retrieveAll = false)
    {
        if (CurrentMessageCollection is not { } entity || SelectedServiceBusConnection is not { } connection)
            return;

        int limit = entity is ServiceBusQueue ? AppSettings.QueueMessageFetchCount : AppSettings.TopicMessageFetchCount;
        MessageFetchOrder order = AppSettings.MessageFetchOrder;
        DateTimeOffset now = DateTimeOffset.Now;
        MessageSnapshot activeTab = entity.GetMessageSnapshot(false);
        MessageSnapshot dlqTab = entity.GetMessageSnapshot(true);
        bool ShouldFetch(MessageSnapshot tab, bool isDlq) => targetIsDlq is bool selected
            ? selected == isDlq
            : force || tab.ShouldFetch(AppSettings.MessageRetrievalPolicy, limit, order, now);

        // On navigation, display the previous snapshot even if the next retrieval fails.
        if (!force)
        {
            ShowSnapshot(entity, false);
            ShowSnapshot(entity, true);
            RefreshRetrievalStatuses();
            RefreshTabHeaders();
        }

        bool active = ShouldFetch(activeTab, false);
        bool deadLetter = ShouldFetch(dlqTab, true);
        if (!force)
        {
            if (!active) LogMessageLoad(entity, isDlq: false, fromCache: true);
            if (!deadLetter) LogMessageLoad(entity, isDlq: true, fromCache: true);
        }
        if (!active && !deadLetter) return;

        int activeGeneration = active ? activeTab.BeginRequest() : 0;
        int dlqGeneration = deadLetter ? dlqTab.BeginRequest() : 0;
        try
        {
            IsBusy = true;
            try
            {
                MessageCollection runtimeInfo = entity switch
                {
                    ServiceBusSubscription subscription => await _topicHelper.GetSubscription(
                        connection, subscription.Topic!.Name, subscription.Name),
                    ServiceBusQueue queue => await _queueHelper.GetQueue(connection, queue.Name),
                    _ => throw new InvalidOperationException("Select a queue or subscription.")
                };
                bool recreated = entity.CreatedAt != runtimeInfo.CreatedAt;
                UpdateRuntimeInfo(entity, runtimeInfo);
                if (recreated)
                {
                    // Reset rejected the requests for the previous instance, including the other tab.
                    active = deadLetter = true;
                    activeGeneration = activeTab.BeginRequest();
                    dlqGeneration = dlqTab.BeginRequest();
                }
            }
            catch (Exception ex)
            {
                LoggingService.Log($"Error fetching message counts: {ex.Message}");
            }

            if (!ReferenceEquals(entity, CurrentMessageCollection)) return;
            bool allActive = (retrieveAll && targetIsDlq == false) || activeTab.PreferRetrieveAll;
            bool allDlq = (retrieveAll && targetIsDlq == true) || dlqTab.PreferRetrieveAll;
            // A bulk operation clears the old rows. If the large read is declined, still show a
            // limited page of survivors. Cancelling an explicit Retrieve All leaves the grid alone.
            bool NeedsLimitedRead(MessageSnapshot tab) => !retrieveAll && tab.Invalid && tab.Messages.Count == 0;

            if (active && allActive && entity.MessageCount > RetrieveAllWarningThreshold &&
                !await ConfirmRetrieveAll(entity is ServiceBusQueue ? "queue" : "subscription", entity.MessageCount))
            {
                active = NeedsLimitedRead(activeTab);
                allActive = false;
            }
            if (!ReferenceEquals(entity, CurrentMessageCollection)) return;
            if (deadLetter && allDlq && entity.DlqCount > RetrieveAllWarningThreshold &&
                !await ConfirmRetrieveAll("dead-letter queue", entity.DlqCount))
            {
                deadLetter = NeedsLimitedRead(dlqTab);
                allDlq = false;
            }
            if (!ReferenceEquals(entity, CurrentMessageCollection)) return;

            await Task.WhenAll(
                active ? FetchMessageTab(entity, connection, false, allActive, limit, order, activeGeneration)
                    : Task.CompletedTask,
                deadLetter ? FetchMessageTab(entity, connection, true, allDlq, limit, order, dlqGeneration)
                    : Task.CompletedTask);
        }
        finally
        {
            FinishMessageOperation();
        }
    }

    private void FinishMessageOperation()
    {
        IsBusy = false;
        RefreshMessageFilterResults();
        RefreshTabHeaders();
        RefreshRetrievalStatuses();
    }

    private void LogMessageLoad(MessageCollection entity, bool isDlq, bool fromCache)
    {
        string tab = isDlq ? "Dead-letter" : "Active";
        string source = fromCache ? "from cache" : "live";
        string path = entity switch
        {
            ServiceBusSubscription subscription => $"{subscription.Topic!.Name}/{subscription.Name}",
            ServiceBusQueue queue => queue.Name,
            _ => throw new InvalidOperationException("Select a queue or subscription.")
        };
        MessageSnapshot snapshot = entity.GetMessageSnapshot(isDlq);
        string timestamp = fromCache && snapshot.UpdatedAt is { } updated
            ? $" · {Services.LoggingService.FormatLastRetrieved(updated, DateTimeOffset.Now)}"
            : string.Empty;
        LoggingService.Log($"{tab} messages loaded {source} ({snapshot.Messages.Count:N0}) for {path}{timestamp}");
    }

    private void ShowSnapshot(MessageCollection entity, bool isDlq)
    {
        ObservableCollection<Message> target = isDlq ? DlqMessages : Messages;
        target.Clear();
        target.AddRange(entity.GetMessageSnapshot(isDlq).Messages);
    }

    private async Task<bool> ConfirmRetrieveAll(string entityType, long count) =>
        await ConfirmMessageOperation("Retrieve All Messages",
            $"The selected {entityType} has {count:N0} messages. Retrieving them all may take some time. Continue?")
        == ButtonResult.Yes;

    private async Task FetchMessageTab(MessageCollection entity, ServiceBusConnectionString connection,
        bool isDlq, bool retrieveAll, int limit, MessageFetchOrder order, int generation)
    {
        MessageSnapshot snapshot = entity.GetMessageSnapshot(isDlq);
        try
        {
            var options = new MessageFetchOptions(retrieveAll ? null : limit, order);
            IList<Message> messages = entity switch
            {
                ServiceBusSubscription subscription when isDlq => await _topicHelper.GetDlqMessages(
                    connection, subscription.Topic!.Name, subscription.Name, options),
                ServiceBusSubscription subscription => await _topicHelper.GetMessagesBySubscription(
                    connection, subscription.Topic!.Name, subscription.Name, options),
                ServiceBusQueue queue when isDlq => await _queueHelper.GetDlqMessages(connection, queue.Name, options),
                ServiceBusQueue queue => await _queueHelper.GetMessages(connection, queue.Name, options),
                _ => throw new InvalidOperationException("Select a queue or subscription.")
            };
            if (!snapshot.TryStore(generation, messages, retrieveAll, limit, order))
            {
                LoggingService.Log(
                    $"Discarded retrieved {(isDlq ? "dead-letter " : "")}messages: the list changed during retrieval.");
                return;
            }

            LogMessageLoad(entity, isDlq, fromCache: false);
            if (ReferenceEquals(entity, CurrentMessageCollection)) ShowSnapshot(entity, isDlq);
        }
        catch (Exception ex)
        {
            snapshot.MarkFailed(generation);
            string fallback = snapshot.UpdatedAt is { } updated
                ? $" Keeping messages from cache · {Services.LoggingService.FormatLastRetrieved(updated, DateTimeOffset.Now)}"
                : string.Empty;
            LoggingService.Log($"Error fetching {(isDlq ? "dead-letter " : "")}messages: {ex.Message}{fallback}");
        }
    }

    public void SetSelectedSubscription(ServiceBusSubscription subscription)
    {
        SelectedTopic = null;
        CurrentSubscription = subscription;
        SelectedServiceBusConnection = subscription.Topic?.ServiceBus?.ConnectionString;
        LoggingService.Log($"Subscription selected: {subscription.Topic?.Name}/{subscription.Name}");
    }

    public void SetSelectedTopic(ServiceBusTopic selectedTopic)
    {
        SelectedTopic = selectedTopic;
        SelectedServiceBusConnection = selectedTopic.ServiceBus?.ConnectionString;
        LoggingService.Log($"Topic selected: {selectedTopic.Name}");
    }

    public void SetSelectedMessage(Message message)
    {
        CurrentMessage = message;
        LoggingService.Log(
            $"Message selected: {message.MessageId} (Application properties: {message.ApplicationProperties.Count})");
    }

    public void SetSelectedQueue(ServiceBusQueue selectedQueue)
    {
        CurrentQueue = selectedQueue;
        SelectedServiceBusConnection = selectedQueue.ServiceBus?.ConnectionString;
        LoggingService.Log($"Queue selected: {selectedQueue.Name}");
    }

    public void SetSelectedServiceBus(ServiceBusResource serviceBus) =>
        SelectedServiceBusConnection = serviceBus.ConnectionString;

    public void RememberTreeFilter()
    {
        if (string.IsNullOrWhiteSpace(SearchText) || _appState.AppSettings.TreeFilterHistoryLimit <= 0) return;

        List<string> history = _appState.TreeFilterHistory;
        if (history.Count > 0 && history[0] == SearchText) return;

        history.Remove(SearchText);
        history.Insert(0, SearchText);
        TrimTreeFilterHistory();
        // The history is shared, so every window's recent-filter menu has to be rebuilt.
        foreach (MainWindowViewModel viewModel in WindowHelper.MainWindowViewModels.Append(this).Distinct())
            viewModel.RaisePropertyChanged(nameof(TreeFilterHistory));
    }

    public void OnTreeFilterHistoryLimitChanged()
    {
        TrimTreeFilterHistory();
        this.RaisePropertyChanged(nameof(TreeFilterHistory));
    }

    public Task ShowSettings() => AppViewModel.ShowSettings();

    public Task SelectMessageColumns(bool dlq) => AppViewModel.SelectMessageColumns(dlq);

    public Task ShowAbout() => AppViewModel.ShowAbout();

    public void Exit() => AppViewModel.Exit();

    public void ClearAllSelections()
    {
        SelectedServiceBusConnection = null;
        CurrentSubscription = null;
        SelectedTopic = null;
        CurrentQueue = null;
        CurrentMessage = null;
        Messages.Clear();
        DlqMessages.Clear();
        RefreshTabHeaders();
        RefreshRetrievalStatuses();
    }

    private void TrimTreeFilterHistory()
    {
        List<string> history = _appState.TreeFilterHistory;
        int limit = Math.Max(0, _appState.AppSettings.TreeFilterHistoryLimit);

        if (history.Count > limit)
            history.RemoveRange(limit, history.Count - limit);
    }
}
