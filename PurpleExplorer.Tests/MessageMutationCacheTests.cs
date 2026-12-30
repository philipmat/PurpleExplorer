using Avalonia.Headless.XUnit;
using PurpleExplorer.Helpers;
using PurpleExplorer.Helpers.Demo;
using PurpleExplorer.Models;
using PurpleExplorer.ViewModels;
using Splat;
using Xunit;

namespace PurpleExplorer.Tests;

public class MessageMutationCacheTests
{
    [AvaloniaFact]
    public async Task TopicMutationInvalidatesHiddenSubscriptionsOnlyInAffectedTopic()
    {
        var state = new AppState();
        state.AppSettings.MessageRetrievalPolicy = MessageRetrievalPolicy.OnDemand;
        state.AppSettings.TopicMessageFetchCount = 1;
        var connection = new ServiceBusConnectionString { ConnectionString = "demo" };
        var bus = new DemoServiceBus();
        Locator.CurrentMutable.RegisterConstant(state, typeof(IAppState));
        Locator.CurrentMutable.RegisterConstant(new DemoQueueHelper(bus, state.AppSettings), typeof(IQueueHelper));
        Locator.CurrentMutable.RegisterConstant(new DemoTopicHelper(bus, state.AppSettings), typeof(ITopicHelper));
        try
        {
            var vm = new MainWindowViewModel();
            Assert.True(await vm.Connect(connection));
            var resource = Assert.Single(vm.FilteredServiceBuses);
            var topic = resource.Topics.Single(t => t.Name == "orders.created");
            var visible = topic.Subscriptions.Single(s => s.Name == "billing");
            var hidden = topic.Subscriptions.Single(s => s.Name == "analytics");
            var other = resource.Topics.First(t => t != topic).Subscriptions.First();

            vm.SetSelectedSubscription(hidden);
            await vm.FetchMessages();
            var active = hidden.GetMessageSnapshot(false);
            var dlq = hidden.GetMessageSnapshot(true);
            Assert.False(active.Failed);
            Assert.False(dlq.Failed);
            var previous = active.UpdatedAt;
            var previousDlq = dlq.UpdatedAt;
            vm.ClearAllSelections();
            vm.SetSelectedSubscription(hidden);
            await vm.FetchMessages();
            Assert.Equal(previous, active.UpdatedAt);
            Assert.Equal(previousDlq, dlq.UpdatedAt);

            vm.SearchText = "billing";
            Assert.Same(visible, Assert.Single(topic.Subscriptions));
            vm.InvalidateTopicMessages(connection, topic.Name);
            Assert.True(visible.GetMessageSnapshot(false).Invalid);
            Assert.True(active.Invalid);
            Assert.False(other.GetMessageSnapshot(false).Invalid);
            Assert.False(dlq.Invalid);

            vm.SearchText = null;
            vm.SetSelectedSubscription(hidden);
            int start = vm.LoggingService.Logs.Length;
            await vm.FetchMessages();
            Assert.Contains("Active messages loaded live", vm.LoggingService.Logs[start..]);
            Assert.Contains("Dead-letter messages loaded from cache", vm.LoggingService.Logs[start..]);
            Assert.Contains($"Last retrieved {previousDlq!.Value.LocalDateTime:G}", vm.LoggingService.Logs[start..]);
            Assert.DoesNotContain("Active messages loaded from cache", vm.LoggingService.Logs[start..]);
            Assert.True(active.UpdatedAt > previous);
            Assert.Equal(previousDlq, dlq.UpdatedAt);
        }
        finally
        {
            Locator.CurrentMutable.UnregisterCurrent(typeof(ITopicHelper));
            Locator.CurrentMutable.UnregisterCurrent(typeof(IQueueHelper));
            Locator.CurrentMutable.UnregisterCurrent(typeof(IAppState));
        }
    }
}
