using System.Reflection;
using System.Windows.Input;
using Avalonia.Input.Platform;
using MsBox.Avalonia.Enums;

namespace PurpleExplorer.Tests;

public class MessageWindowTests
{
    [AvaloniaFact]
    public async Task SendMessagePreservesMultilinePaste()
    {
        const string body = "first line\n\n  indented line\nlast line";
        var vm = new AddMessageWindowViewModal(new AppState());
        var window = new AddMessageWindow { DataContext = vm };
        window.Show();
        try
        {
            var editor = window.FindControl<TextBox>("MessageBody")!;
            editor.Focus();
            await window.Clipboard!.SetTextAsync(body);
            editor.Paste();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(body, vm.Message);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public Task ActiveAndDeadLetterMessagesOpenInIndependentWindows() => WithMainWindow(async (main, vm) =>
    {
        await Select(vm, vm.FilteredServiceBuses[0].Queues.First(q => q.MessageCount > 1 && q.DlqCount > 0));

        main.OpenMessageWindow(vm.Messages[0]);
        main.OpenMessageWindow(vm.Messages[1]);
        main.OpenMessageWindow(vm.DlqMessages[0]);
        var windows = OpenWindows(main);
        Assert.Equal(3, windows.Length);
        Assert.All(windows, window => Assert.True(window.IsVisible));
        Assert.All(windows, window => Assert.Null(window.Owner));
        Assert.True(main.IsEnabled);
        Assert.Equal(3, windows.Select(window => window.Title).Distinct().Count());
        Assert.Contains("(dead-letter)", windows[2].Title);

        // The same message, reloaded as a new instance, reuses its window.
        await vm.FetchMessages();
        main.OpenMessageWindow(vm.Messages.Single(m => m.SequenceNumber == Details(windows[0]).CurrentMessage!.SequenceNumber));
        Assert.Equal(windows, OpenWindows(main));

        // Other windows stay open when one closes, and all go with the main window.
        Details(windows[1]).CloseWindowCommand.Execute(windows[1]);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([windows[0], windows[2]], OpenWindows(main));
        main.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(OpenWindows(main));
        Assert.False(windows[0].IsVisible);
    });

    [AvaloniaTheory]
    [InlineData("delete", false)]
    [InlineData("delete", true)]
    [InlineData("dead-letter", false)]
    [InlineData("resubmit", true)]
    public Task ActionAffectsItsOwnMessageAfterTheListWasReloaded(string action, bool dlq) =>
        WithMainWindow(async (main, vm) =>
        {
            var queue = vm.FilteredServiceBuses[0].Queues.First(q => q.MessageCount > 1 && q.DlqCount > 1);
            await Select(vm, queue);
            var list = dlq ? vm.DlqMessages : vm.Messages;
            var target = list[0];
            var other = list[1];
            var details = CreateDetails(vm, target);
            var window = new MessageDetailsWindow { DataContext = details };
            window.Show();

            await vm.FetchMessages();
            Assert.DoesNotContain(target, list);
            vm.SetSelectedMessage(other);

            await Run(action, details, window);

            Assert.True(details.MessageDeleted, vm.LoggingService.Logs);
            Assert.False(window.IsVisible);
            Assert.DoesNotContain(list, m => m.SequenceNumber == target.SequenceNumber);
            Assert.Contains(list, m => m.SequenceNumber == other.SequenceNumber);
        });

    [AvaloniaFact]
    public Task ActionLeavesAnotherSelectedEntityAloneAndSurvivesClosingTheWindow() =>
        WithMainWindow(async (main, vm) =>
        {
            var queues = vm.FilteredServiceBuses[0].Queues.Where(q => q.MessageCount > 0).Take(2).ToArray();
            await Select(vm, queues[0]);
            var details = CreateDetails(vm, vm.Messages[0]);
            var window = new MessageDetailsWindow { DataContext = details };
            window.Show();
            long count = queues[0].MessageCount;

            await Select(vm, queues[1]);
            var shown = vm.Messages.ToArray();
            window.Close();
            await Run("delete", details, window);

            Assert.True(details.MessageDeleted, vm.LoggingService.Logs);
            Assert.Equal(count - 1, queues[0].MessageCount);
            Assert.Equal(shown, vm.Messages);
        });

    [AvaloniaFact]
    public Task FailedDeadLetterMarksTheListStaleBeforeShowingTheError() => WithMainWindow(async (main, vm) =>
    {
        var queue = vm.FilteredServiceBuses[0].Queues.First(q => q.MessageCount > 0);
        await Select(vm, queue);
        var details = CreateDetails(vm, vm.Messages[0], DateTimeOffset.UnixEpoch);
        var window = new MessageDetailsWindow { DataContext = details };
        window.Show();
        int rows = vm.Messages.Count;

        await Run("dead-letter", details, window);

        Assert.False(details.MessageDeleted);
        Assert.True(window.IsVisible);
        Assert.Equal(rows, vm.Messages.Count);
        Assert.Contains("Refresh needed", vm.MessagesRetrievalStatus);
        window.Close();
    });

    [AvaloniaFact]
    public Task ReuseSettingShowsTheNextMessageInTheSameWindow() => WithMainWindow(async (main, vm) =>
    {
        vm.AppSettings.MessageWindow = MessageWindowPreference.ReuseWindow;
        await Select(vm, vm.FilteredServiceBuses[0].Queues.First(q => q.MessageCount > 1 && q.DlqCount > 1));

        main.OpenMessageWindow(vm.Messages[0]);
        var window = Assert.Single(OpenWindows(main));
        main.OpenMessageWindow(vm.DlqMessages[0]);
        Assert.Same(window, Assert.Single(OpenWindows(main)));
        Assert.Same(vm.DlqMessages[0], Details(window).CurrentMessage);
        Assert.Contains(vm.DlqMessages[0].MessageId, window.Title);

        // An untouched edit has nothing to lose; a changed one keeps its window.
        Details(window).EditContentCommand.Execute(null);
        main.OpenMessageWindow(vm.DlqMessages[1]);
        Assert.Same(window, Assert.Single(OpenWindows(main)));
        Details(window).EditContentCommand.Execute(null);
        Details(window).EditedContent += " changed";
        main.OpenMessageWindow(vm.Messages[1]);
        Assert.Equal(2, OpenWindows(main).Length);
        Assert.Same(vm.DlqMessages[1], Details(window).CurrentMessage);

        // A second main window takes over the reusable window, and then owns it.
        var second = new MainWindow { PromptForConnectionOnOpen = false, DataContext = vm };
        second.Show();
        second.OpenMessageWindow(vm.Messages[0]);
        Assert.Same(window, Assert.Single(OpenWindows(main)));
        Assert.Single(OpenWindows(second));
        second.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(OpenWindows(second));
        Assert.Single(OpenWindows(main));
    });

    [AvaloniaFact]
    public Task WindowIsNotReusedWhileItsActionIsPending() => WithMainWindow(async (main, vm) =>
    {
        vm.AppSettings.MessageWindow = MessageWindowPreference.ReuseWindow;
        await Select(vm, vm.FilteredServiceBuses[0].Queues.First(q => q.MessageCount > 1));
        main.OpenMessageWindow(vm.Messages[0]);
        var window = Assert.Single(OpenWindows(main));
        var details = CreateDetails(vm, vm.Messages[0]);
        details.Confirmation = new TaskCompletionSource<ButtonResult>();
        window.DataContext = details;

        details.DeleteMessageCommand.Execute(window);
        Assert.False(details.CanBeReplaced);
        main.OpenMessageWindow(vm.Messages[1]);
        Assert.Equal(2, OpenWindows(main).Length);
        Assert.Same(details, window.DataContext);

        details.Confirmation.SetResult(ButtonResult.No);
        Dispatcher.UIThread.RunJobs();
        Assert.True(details.CanBeReplaced);
        Assert.True(window.IsVisible);
    });

    [AvaloniaFact]
    public Task ClosingTheMainWindowAsksBeforeDiscardingEdits() => WithMainWindow(async (main, vm) =>
    {
        await Select(vm, vm.FilteredServiceBuses[0].Queues.First(q => q.DlqCount > 0));
        main.OpenMessageWindow(vm.DlqMessages[0]);
        var window = Assert.Single(OpenWindows(main));
        Details(window).EditContentCommand.Execute(null);
        Details(window).EditedContent += " changed";

        main.AllowClose = false;
        main.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, main.CloseConfirmations);
        Assert.True(main.IsVisible);
        Assert.True(window.IsVisible);

        main.AllowClose = true;
        main.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, main.CloseConfirmations);
        Assert.False(main.IsVisible);
        Assert.False(window.IsVisible);
    });

    [AvaloniaFact]
    public Task NewWindowTakesAFreeCascadePosition() => WithMainWindow(async (main, vm) =>
    {
        await Select(vm, vm.FilteredServiceBuses[0].Queues.First(q => q.MessageCount > 2));
        main.OpenMessageWindow(vm.Messages[0]);
        main.OpenMessageWindow(vm.Messages[1]);
        OpenWindows(main)[0].Close();
        Dispatcher.UIThread.RunJobs();
        main.OpenMessageWindow(vm.Messages[2]);

        Assert.Equal([1, 0], OpenWindows(main).Select(window => window.CascadeSlot));
    });

    [AvaloniaFact]
    public Task ResubmitInvalidatesActiveMessagesRetrievedWhileSending() => WithMainWindow(async (main, vm) =>
    {
        var queue = vm.FilteredServiceBuses[0].Queues.First(q => q.DlqCount > 0);
        await Select(vm, queue);
        var active = queue.GetMessageSnapshot(false);
        var details = CreateDetails(vm, vm.DlqMessages[0]);
        var window = new MessageDetailsWindow { DataContext = details };
        window.Show();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        details.MessageOperationCompleted += (_, _) => completed.TrySetResult();

        details.ResubmitMessageCommand.Execute(window);
        Assert.True(active.Invalid);
        active.Store([], true, 100, MessageFetchOrder.Earliest);
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(details.MessageDeleted, vm.LoggingService.Logs);
        Assert.True(active.Invalid);
    });

    [AvaloniaFact]
    public void MessageWindowSettingDefaultsToNewWindowsAndPersists()
    {
        Assert.Equal(MessageWindowPreference.NewWindow,
            JsonConvert.DeserializeObject<AppSettings>("{}")!.MessageWindow);
        Assert.Equal(Enum.GetValues<MessageWindowPreference>(),
            AppSettingsWindow.MessageWindowOptions.Select(option => option.Key));

        var state = new AppState();
        var window = new AppSettingsWindow { DataContext = state };
        window.Show();
        try
        {
            var combo = window.FindControl<ComboBox>("MessageWindowComboBox")!;
            Assert.Equal(MessageWindowPreference.NewWindow, combo.SelectedValue);
            combo.SelectedValue = MessageWindowPreference.ReuseWindow;
            Dispatcher.UIThread.RunJobs();
            var restored = JsonConvert.DeserializeObject<AppSettings>(JsonConvert.SerializeObject(state.AppSettings))!;
            Assert.Equal(MessageWindowPreference.ReuseWindow, restored.MessageWindow);
        }
        finally
        {
            window.Close();
        }
    }

    private static MessageDetailsWindow[] OpenWindows(MainWindow main) =>
        ((List<MessageDetailsWindow>)typeof(MainWindow)
            .GetField("MessageWindows", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!)
        .Where(window => window.Opener == main).ToArray();

    private static MessageDetailsWindowViewModel Details(Window window) =>
        (MessageDetailsWindowViewModel)window.DataContext!;

    private static async Task Select(MainWindowViewModel vm, ServiceBusQueue queue)
    {
        vm.ClearAllSelections();
        vm.SetSelectedQueue(queue);
        await vm.FetchMessages();
    }

    private static ConfirmedDetails CreateDetails(
        MainWindowViewModel vm, Message message, DateTimeOffset? createdAt = null)
    {
        var details = new ConfirmedDetails(vm)
        {
            CurrentMessage = message,
            Queue = vm.CurrentQueue,
            Subscription = null,
            MessageEntityCreatedAt = createdAt ?? vm.CurrentQueue!.CreatedAt
        };
        details.MessageOperationCompleted += (_, _) => vm.OnMessageOperationCompleted(details);
        return details;
    }

    private static async Task Run(string action, MessageDetailsWindowViewModel details, Window window)
    {
        // The event precedes the window closing, so the test must not resume inside it.
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        details.MessageOperationCompleted += (_, _) => completed.TrySetResult();
        ICommand command = action switch
        {
            "delete" => details.DeleteMessageCommand,
            "dead-letter" => details.DeadLetterMessageCommand,
            _ => details.ResubmitMessageCommand
        };
        command.Execute(window);
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WithMainWindow(Func<TestMainWindow, MainWindowViewModel, Task> test)
    {
        var state = new AppState();
        state.AppSettings.MessageRetrievalPolicy = MessageRetrievalPolicy.EveryTime;
        var bus = new DemoServiceBus();
        Locator.CurrentMutable.RegisterConstant(state, typeof(IAppState));
        Locator.CurrentMutable.RegisterConstant(new DemoQueueHelper(bus, state.AppSettings), typeof(IQueueHelper));
        Locator.CurrentMutable.RegisterConstant(new DemoTopicHelper(bus, state.AppSettings), typeof(ITopicHelper));
        var vm = new MainWindowViewModel();
        var main = new TestMainWindow { PromptForConnectionOnOpen = false, DataContext = vm };
        try
        {
            main.Show();
            Assert.True(await vm.Connect(new ServiceBusConnectionString { ConnectionString = "demo" }));
            await test(main, vm);
        }
        finally
        {
            main.AllowClose = true;
            main.Close();
            Dispatcher.UIThread.RunJobs();
            Locator.CurrentMutable.UnregisterCurrent(typeof(ITopicHelper));
            Locator.CurrentMutable.UnregisterCurrent(typeof(IQueueHelper));
            Locator.CurrentMutable.UnregisterCurrent(typeof(IAppState));
        }
    }

    private sealed class TestMainWindow : MainWindow
    {
        public bool AllowClose { get; set; } = true;
        public int CloseConfirmations { get; private set; }

        protected override async Task<bool> ConfirmClose(string message)
        {
            CloseConfirmations++;
            // Like the real dialog, answer only after the closing event has returned.
            await Task.Yield();
            return AllowClose;
        }
    }

    private sealed class ConfirmedDetails(MainWindowViewModel main) : MessageDetailsWindowViewModel(
        loggingService: main.LoggingService, invalidateTopicMessages: main.InvalidateTopicMessages)
    {
        public TaskCompletionSource<ButtonResult>? Confirmation { get; set; }

        protected override Task<ButtonResult> ConfirmMessageOperation(Window owner, string title, string message) =>
            Confirmation?.Task ?? Task.FromResult(ButtonResult.Yes);
    }
}
