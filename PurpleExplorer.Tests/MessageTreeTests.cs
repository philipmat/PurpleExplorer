using System.Reactive;
using PurpleExplorer.Services;

namespace PurpleExplorer.Tests;

public class MessageTreeTests
{
    [Theory]
    [InlineData(-1, "just now")]
    [InlineData(0, "just now")]
    [InlineData(1, "1 second ago")]
    [InlineData(59, "59 seconds ago")]
    [InlineData(60, "1 minute ago")]
    [InlineData(189, "3 minutes ago")]
    [InlineData(3600, "1 hour ago")]
    [InlineData(86399, "23 hours ago")]
    [InlineData(86400, "1 day ago")]
    [InlineData(172800, "2 days ago")]
    public void CacheLogShowsElapsedTime(int seconds, string expected)
    {
        var retrieved = DateTimeOffset.Now;
        Assert.Equal($"Last retrieved {retrieved.LocalDateTime:G} ({expected})",
            LoggingService.FormatLastRetrieved(retrieved, retrieved.AddSeconds(seconds)));
    }

    [AvaloniaFact]
    public async Task RetrieveAllSurvivesTreeNavigationAndRefresh()
    {
        var state = new AppState();
        state.AppSettings.QueueMessageFetchCount = 1;
        var bus = new DemoServiceBus();
        var queues = new TestQueueHelper(bus, state.AppSettings);
        var connection = new ServiceBusConnectionString { ConnectionString = "demo" };
        Locator.CurrentMutable.RegisterConstant(state, typeof(IAppState));
        Locator.CurrentMutable.RegisterConstant(queues, typeof(IQueueHelper));
        Locator.CurrentMutable.RegisterConstant(new DemoTopicHelper(bus, state.AppSettings), typeof(ITopicHelper));
        var vm = new MainWindowViewModel();
        var window = new MainWindow { PromptForConnectionOnOpen = false, DataContext = vm };
        try
        {
            window.Show();
            Assert.True(await vm.Connect(connection));
            var tree = window.FindControl<TreeView>("NamespaceTree")!;
            var resource = Assert.Single(vm.FilteredServiceBuses);
            var first = resource.Queues.First(q => q.MessageCount > 1);
            var second = resource.Queues.First(q => q != first);

            async Task Select(ServiceBusQueue queue)
            {
                tree.SelectedItem = queue;
                Assert.Same(queue, vm.CurrentQueue);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while (vm.IsBusy) await Task.Delay(10, timeout.Token);
            }

            await Select(first);
            Assert.Single(vm.Messages);
            Assert.Contains("Active messages loaded live (1)", vm.LoggingService.Logs);
            Assert.Contains("Dead-letter messages loaded live", vm.LoggingService.Logs);
            int start = vm.LoggingService.Logs.Length;
            await vm.RetrieveAllMessagesCommand.Execute(0);
            Assert.Contains("Active messages loaded live", vm.LoggingService.Logs[start..]);
            Assert.DoesNotContain("Dead-letter messages loaded", vm.LoggingService.Logs[start..]);
            var count = vm.Messages.Count;
            Assert.True(count > 1);
            await Select(second);
            await Select(first);
            Assert.Equal(count, vm.Messages.Count);
            state.AppSettings.MessageRetrievalPolicy = MessageRetrievalPolicy.OnDemand;
            await Select(second);
            await queues.SendMessage(connection, first.Name, "new arrival");
            int before = queues.Requests;
            var retrieved = first.GetMessageSnapshot(false).UpdatedAt!.Value;
            start = vm.LoggingService.Logs.Length;
            await Select(first);
            Assert.Contains($"Active messages loaded from cache ({count:N0}) for {first.Name} · Last retrieved {retrieved.LocalDateTime:G} (",
                vm.LoggingService.Logs[start..]);
            Assert.Equal(retrieved, first.GetMessageSnapshot(false).UpdatedAt);
            Assert.Contains("Dead-letter messages loaded from cache", vm.LoggingService.Logs[start..]);
            Assert.DoesNotContain("loaded live", vm.LoggingService.Logs[start..]);
            Assert.Equal(before, queues.Requests);
            Assert.Equal(count, vm.Messages.Count);
            Assert.Equal(count, first.MessageCount);
            start = vm.LoggingService.Logs.Length;
            await vm.RefreshCommand.Execute(Unit.Default);
            Assert.Contains("Active messages loaded live", vm.LoggingService.Logs[start..]);
            Assert.DoesNotContain("loaded from cache", vm.LoggingService.Logs[start..]);
            Assert.DoesNotContain("Last retrieved", vm.LoggingService.Logs[start..]);
            Assert.Equal(count + 1, vm.Messages.Count);

            queues.FailListing = true;
            await vm.RefreshCommand.Execute(Unit.Default);
            Assert.Equal(count + 1, vm.Messages.Count);
            Assert.Contains("failed", vm.MessagesRetrievalStatus);
            Assert.False(vm.IsBusy);
        }
        finally
        {
            window.Close();
            Locator.CurrentMutable.UnregisterCurrent(typeof(ITopicHelper));
            Locator.CurrentMutable.UnregisterCurrent(typeof(IQueueHelper));
            Locator.CurrentMutable.UnregisterCurrent(typeof(IAppState));
        }
    }

    [AvaloniaFact]
    public async Task FilteringKeepsMatchingQueueAndClearsSelectionOnceForInvalidRegex()
    {
        var state = new AppState();
        var bus = new DemoServiceBus();
        Locator.CurrentMutable.RegisterConstant(state, typeof(IAppState));
        Locator.CurrentMutable.RegisterConstant(new DemoQueueHelper(bus, state.AppSettings), typeof(IQueueHelper));
        Locator.CurrentMutable.RegisterConstant(new DemoTopicHelper(bus, state.AppSettings), typeof(ITopicHelper));
        try
        {
            var vm = new MainWindowViewModel();
            Assert.True(await vm.Connect(new ServiceBusConnectionString { ConnectionString = "demo" }));
            var resource = Assert.Single(vm.FilteredServiceBuses);
            var queue = resource.Queues.First();
            vm.SetSelectedQueue(queue);
            Assert.Same(queue, vm.CurrentQueue);
            var invalidations = 0;
            vm.TreeSelectionInvalidated += (_, _) => invalidations++;

            vm.SearchText = queue.Name;
            Assert.Same(resource, Assert.Single(vm.FilteredServiceBuses));
            Assert.Contains(queue, resource.Queues);
            Assert.Same(queue, vm.CurrentQueue);
            Assert.Equal(0, invalidations);

            vm.IsRegex = true;
            Assert.Same(queue, vm.CurrentQueue);
            vm.SearchText = "[";
            Assert.Null(vm.CurrentQueue);
            Assert.Equal(1, invalidations);
            Assert.Empty(vm.FilteredServiceBuses);
        }
        finally
        {
            Locator.CurrentMutable.UnregisterCurrent(typeof(ITopicHelper));
            Locator.CurrentMutable.UnregisterCurrent(typeof(IQueueHelper));
            Locator.CurrentMutable.UnregisterCurrent(typeof(IAppState));
        }
    }

    private sealed class TestQueueHelper(DemoServiceBus bus, AppSettings settings)
        : DemoQueueHelper(bus, settings), IQueueHelper
    {
        public bool FailListing { get; set; }
        public int Requests { get; private set; }

        Task<ServiceBusQueue> IQueueHelper.GetQueue(ServiceBusConnectionString connection, string name)
        {
            Requests++;
            return GetQueue(connection, name);
        }

        Task<IList<Message>> IQueueHelper.GetMessages(ServiceBusConnectionString connection, string name, MessageFetchOptions options)
        {
            Requests++;
            return GetMessages(connection, name, options);
        }

        Task<IList<Message>> IQueueHelper.GetDlqMessages(ServiceBusConnectionString connection, string name, MessageFetchOptions options)
        {
            Requests++;
            return GetDlqMessages(connection, name, options);
        }

        Task<IList<ServiceBusQueue>> IQueueHelper.GetQueues(ServiceBusConnectionString connection) =>
            FailListing ? throw new InvalidOperationException("Queue listing failed") : GetQueues(connection);
    }
}
