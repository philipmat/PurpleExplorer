using System.Reactive;
using System.Reactive.Linq;
using Avalonia.Headless.XUnit;
using MsBox.Avalonia.Enums;
using PurpleExplorer.Helpers;
using PurpleExplorer.Helpers.Demo;
using PurpleExplorer.Models;
using PurpleExplorer.ViewModels;
using Splat;
using Xunit;

namespace PurpleExplorer.Tests;

public class MessageCacheRegressionTests
{
    [AvaloniaFact]
    public async Task LimitedTabBackfillsAfterSelectedPurge()
    {
        using var context = new Context();
        var queue = await context.Connect();
        var vm = context.ViewModel;
        vm.SetSelectedQueue(queue);
        await vm.FetchMessages();
        var first = Assert.Single(vm.Messages);
        var dlqTime = queue.GetMessageSnapshot(true).UpdatedAt;

        await vm.PurgeMessagesCommand.Execute(new[] { first });
        Assert.Empty(vm.Messages);
        vm.ClearAllSelections();
        vm.SetSelectedQueue(queue);
        await vm.FetchMessages();

        Assert.NotEqual(first.SequenceNumber, Assert.Single(vm.Messages).SequenceNumber);
        Assert.Equal(dlqTime, queue.GetMessageSnapshot(true).UpdatedAt);
    }

    [AvaloniaFact]
    public async Task FullPurgeReloadsPeekableSurvivorsAndRuntimeCount()
    {
        using var context = new Context();
        var queue = await context.Connect();
        var vm = context.ViewModel;
        vm.SetSelectedQueue(queue);
        await vm.FetchMessages();
        var first = Assert.Single(vm.Messages);
        var dlqTime = queue.GetMessageSnapshot(true).UpdatedAt;
        long count = queue.MessageCount;

        await vm.PurgeMessagesCommand.Execute(Array.Empty<Message>());

        Assert.Equal(count - 1, queue.MessageCount);
        Assert.NotEqual(first.SequenceNumber, Assert.Single(vm.Messages).SequenceNumber);
        Assert.Same(vm.Messages[0], Assert.Single(queue.GetMessageSnapshot(false).Messages));
        Assert.Equal(dlqTime, queue.GetMessageSnapshot(true).UpdatedAt);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecliningLargeReadAfterPurgeShowsLimitedSurvivors(bool isDlq)
    {
        using var context = new Context();
        var queue = await context.Connect();
        var vm = context.ViewModel;
        vm.SetSelectedQueue(queue);
        await vm.RetrieveAllMessagesCommand.Execute(isDlq ? 1 : 0);
        var snapshot = queue.GetMessageSnapshot(isDlq);
        Assert.True(snapshot.RetrieveAll);

        Task ReplaceMessages(int count) => context.Bus.ExecuteAsync(context.Connection, ns =>
        {
            var entity = ns.GetQueue(queue.Name);
            entity.Clear(isDlq);
            for (int i = 0; i < count; i++)
            {
                var message = new DemoMessage { MessageId = i.ToString(), Body = BinaryData.FromString("test") };
                if (isDlq) entity.EnqueueDeadLetter(message, DateTimeOffset.UtcNow);
                else entity.Enqueue(message);
            }
        }, 0);

        await ReplaceMessages(1002);
        var purge = isDlq ? vm.PurgeDeadLetterMessagesCommand : vm.PurgeMessagesCommand;
        await purge.Execute(Array.Empty<Message>());

        Assert.Equal(1001, isDlq ? queue.DlqCount : queue.MessageCount);
        Assert.Equal("1", Assert.Single(isDlq ? vm.DlqMessages : vm.Messages).MessageId);
        Assert.False(snapshot.RetrieveAll);
        Assert.True(snapshot.IsUsable(1, MessageFetchOrder.Earliest));

        await vm.RetrieveAllMessagesCommand.Execute(isDlq ? 1 : 0);
        Assert.Equal("1", Assert.Single(isDlq ? vm.DlqMessages : vm.Messages).MessageId);
        Assert.False(snapshot.RetrieveAll);

        // A subsequent refresh should still honor the original Retrieve All choice.
        await ReplaceMessages(2);
        await vm.RefreshCommand.Execute(Unit.Default);
        Assert.True(snapshot.RetrieveAll);
        Assert.Equal(2, snapshot.Messages.Count);
    }

    [AvaloniaFact]
    public async Task BulkRequeueKeepsSurvivingDlqVisibleWhenRuntimeLookupFails()
    {
        using var context = new Context();
        var queue = await context.Connect();
        var vm = context.ViewModel;
        await context.Bus.ExecuteAsync(context.Connection, ns =>
        {
            var entity = ns.GetQueue(queue.Name);
            entity.Clear(true);
            foreach (string id in new[] { "available", "locked" })
                entity.EnqueueDeadLetter(new DemoMessage { MessageId = id, Body = BinaryData.FromString(id) },
                    DateTimeOffset.UtcNow);
        }, 0);
        vm.SetSelectedQueue(queue);
        await vm.FetchMessages();
        Assert.Equal(2, queue.DlqCount);
        vm.ShowDlqOnly = true;

        await vm.TransferDeadLetterMessagesCommand.Execute(Array.Empty<Message>());

        Assert.Contains("Error fetching message counts", vm.LoggingService.Logs);
        Assert.Same(queue, vm.CurrentQueue);
        Assert.Contains(queue, Assert.Single(vm.FilteredServiceBuses).Queues);
        Assert.Equal("locked", Assert.Single(vm.DlqMessages).MessageId);
        Assert.Equal(2, queue.DlqCount);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CachedSelectionCannotPurgeOrTransferFromReplacementQueue(bool transfer)
    {
        using var context = new Context();
        var queue = await context.Connect();
        var vm = context.ViewModel;
        var row = new DemoMessage { MessageId = "same-id", Body = BinaryData.FromString("payload") };
        await context.Bus.ExecuteAsync(context.Connection, ns =>
            ns.GetQueue(queue.Name).EnqueueDeadLetter(row, DateTimeOffset.UtcNow), 0);
        vm.SetSelectedQueue(queue);
        await vm.FetchMessages();
        var cached = Assert.Single(vm.DlqMessages);
        vm.ClearAllSelections();

        var replacement = new DemoEntity(queue.Name, cached.SequenceNumber);
        replacement.EnqueueDeadLetter(row, DateTimeOffset.UtcNow);
        await context.Bus.ExecuteAsync(context.Connection, ns => { ns.Queues[queue.Name] = replacement; }, 0);
        vm.SetSelectedQueue(queue);
        await vm.FetchMessages();
        Assert.Same(cached, Assert.Single(vm.DlqMessages));

        var command = transfer ? vm.TransferDeadLetterMessagesCommand : vm.PurgeDeadLetterMessagesCommand;
        await command.Execute(new[] { cached });

        Assert.Contains("could not be verified", vm.LoggingService.Logs);
        Assert.Same(cached, Assert.Single(vm.DlqMessages));
        Assert.True(queue.GetMessageSnapshot(true).Invalid);
        Assert.Equal(1, replacement.DeadLetterMessageCount);
        Assert.Equal(0, replacement.ActiveMessageCount);
    }

    [AvaloniaFact]
    public async Task PeekUsesSettingsCapturedBeforeRuntimeLookup()
    {
        using var context = new Context();
        var queue = await context.Connect();
        var vm = context.ViewModel;
        vm.SetSelectedQueue(queue);
        var expected = await context.Bus.ExecuteAsync(context.Connection, ns =>
            ns.GetQueue(queue.Name).Peek(false, 1, MessageFetchOrder.Earliest).Single(), 0);

        Task fetch = vm.FetchMessages();
        context.Settings.QueueMessageFetchCount = 2;
        context.Settings.MessageFetchOrder = MessageFetchOrder.MostRecent;
        await fetch;
        context.Settings.QueueMessageFetchCount = 1;
        context.Settings.MessageFetchOrder = MessageFetchOrder.Earliest;
        var previous = queue.GetMessageSnapshot(false).UpdatedAt;
        await vm.FetchMessages();

        Assert.Equal(expected.SequenceNumber, Assert.Single(vm.Messages).SequenceNumber);
        Assert.Equal(previous, queue.GetMessageSnapshot(false).UpdatedAt);
    }

    [AvaloniaFact]
    public async Task NamespaceRefreshDiscardsBothTabsOfRecreatedQueuesAndSubscriptions()
    {
        using var context = new Context();
        var queue = await context.Connect();
        var vm = context.ViewModel;
        var resource = Assert.Single(vm.FilteredServiceBuses);
        var topic = resource.Topics.First(t => t.Subscriptions.Any(s => s.MessageCount > 0));
        var subscription = topic.Subscriptions.First(s => s.MessageCount > 0);
        vm.SetSelectedQueue(queue);
        await vm.FetchMessages();
        vm.ClearAllSelections();
        vm.SetSelectedSubscription(subscription);
        await vm.FetchMessages();
        vm.ClearAllSelections();
        vm.SetSelectedServiceBus(resource);

        await context.Bus.ExecuteAsync(context.Connection, ns =>
        {
            ns.Queues[queue.Name] = new DemoEntity(queue.Name, 1);
            ns.DeleteSubscription(topic.Name, subscription.Name);
            ns.CreateSubscription(topic.Name, subscription.Name);
        }, 0);
        await vm.RefreshCommand.Execute(Unit.Default);

        foreach (MessageCollection entity in new MessageCollection[] { queue, subscription })
        {
            Assert.Null(entity.GetMessageSnapshot(false).UpdatedAt);
            Assert.Null(entity.GetMessageSnapshot(true).UpdatedAt);
            Assert.Empty(entity.GetMessageSnapshot(false).Messages);
        }

        vm.SetSelectedQueue(queue);
        await vm.FetchMessages();
        Assert.Empty(vm.Messages);
        Assert.NotNull(queue.GetMessageSnapshot(false).UpdatedAt);
    }

    private sealed class Context : IDisposable
    {
        public Context()
        {
            var state = new AppState();
            Settings = state.AppSettings;
            Settings.MessageRetrievalPolicy = MessageRetrievalPolicy.OnDemand;
            Settings.QueueMessageFetchCount = 1;
            Locator.CurrentMutable.RegisterConstant(state, typeof(IAppState));
            Locator.CurrentMutable.RegisterConstant(new QueueHelperWithSurvivors(Bus, Settings), typeof(IQueueHelper));
            Locator.CurrentMutable.RegisterConstant(new DemoTopicHelper(Bus, Settings), typeof(ITopicHelper));
            ViewModel = new ConfirmingViewModel();
        }

        public AppSettings Settings { get; }
        public DemoServiceBus Bus { get; } = new();
        public ServiceBusConnectionString Connection { get; } = new() { ConnectionString = "demo" };
        public MainWindowViewModel ViewModel { get; }

        public async Task<ServiceBusQueue> Connect()
        {
            Assert.True(await ViewModel.Connect(Connection));
            return Assert.Single(ViewModel.FilteredServiceBuses).Queues.First(q => q.MessageCount > 1);
        }

        public void Dispose()
        {
            Locator.CurrentMutable.UnregisterCurrent(typeof(ITopicHelper));
            Locator.CurrentMutable.UnregisterCurrent(typeof(IQueueHelper));
            Locator.CurrentMutable.UnregisterCurrent(typeof(IAppState));
        }
    }

    private sealed class ConfirmingViewModel : MainWindowViewModel
    {
        protected override Task<ButtonResult> ConfirmMessageOperation(string title, string message) =>
            Task.FromResult(title == "Retrieve All Messages" ? ButtonResult.No : ButtonResult.Yes);
    }

    private sealed class QueueHelperWithSurvivors : DemoQueueHelper, IQueueHelper
    {
        private readonly DemoServiceBus _bus;
        private bool _failRuntimeLookup;

        public QueueHelperWithSurvivors(DemoServiceBus bus, AppSettings settings) : base(bus, settings)
        {
            _bus = bus;
        }

        private Task<DateTimeOffset> CreatedAt(ServiceBusConnectionString connection, string queue) =>
            _bus.ExecuteAsync(connection, ns => ns.GetQueue(queue).CreatedAt, 0);

        Task<ServiceBusQueue> IQueueHelper.GetQueue(ServiceBusConnectionString connection, string queue) =>
            _failRuntimeLookup ? throw new InvalidOperationException("Runtime lookup failed") : GetQueue(connection, queue);

        async Task<long> IQueueHelper.TransferDlqMessages(ServiceBusConnectionString connection, string queue)
        {
            var rows = await GetDlqMessages(connection, queue, new MessageFetchOptions(1, MessageFetchOrder.Earliest));
            await ResubmitDlqMessage(connection, queue, rows.Single(), await CreatedAt(connection, queue));
            _failRuntimeLookup = true;
            return 1;
        }

        // Simulate a receive that finds one available message and skips the remaining deferred rows.
        async Task<long> IQueueHelper.PurgeMessages(ServiceBusConnectionString connection, string queue, bool isDlq)
        {
            var options = new MessageFetchOptions(1, MessageFetchOrder.Earliest);
            var rows = isDlq
                ? await GetDlqMessages(connection, queue, options)
                : await GetMessages(connection, queue, options);
            await DeleteMessage(connection, queue, rows.Single(), isDlq, await CreatedAt(connection, queue));
            return 1;
        }
    }
}
