using Newtonsoft.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using PurpleExplorer.Models;
using PurpleExplorer.Views;
using Xunit;

namespace PurpleExplorer.Tests;

public class MessageRetrievalPolicySettingsTests
{
    [AvaloniaFact]
    public void SettingsControlUpdatesPolicyInBothDirections()
    {
        var state = new AppState();
        var window = new AppSettingsWindow { DataContext = state };
        window.Show();
        try
        {
            var combo = window.FindControl<ComboBox>("MessageRetrievalPolicyComboBox")!;
            Assert.Equal(MessageRetrievalPolicy.EveryTime, combo.SelectedValue);
            combo.SelectedValue = MessageRetrievalPolicy.OnDemand;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(MessageRetrievalPolicy.OnDemand, state.AppSettings.MessageRetrievalPolicy);
            state.AppSettings.MessageRetrievalPolicy = MessageRetrievalPolicy.OncePerMinute;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(MessageRetrievalPolicy.OncePerMinute, combo.SelectedValue);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void ExistingSettingsDefaultToEveryTime()
    {
        var settings = JsonConvert.DeserializeObject<AppSettings>("{}")!;
        Assert.Equal(MessageRetrievalPolicy.EveryTime, settings.MessageRetrievalPolicy);
    }

    [Theory]
    [InlineData(MessageRetrievalPolicy.EveryTime)]
    [InlineData(MessageRetrievalPolicy.OncePerMinute)]
    [InlineData(MessageRetrievalPolicy.OnDemand)]
    public void PolicyPersistsAndNotifiesChanges(MessageRetrievalPolicy policy)
    {
        var settings = new AppSettings();
        string? changed = null;
        settings.PropertyChanged += (_, e) => changed = e.PropertyName;
        settings.MessageRetrievalPolicy = policy;
        if (policy != MessageRetrievalPolicy.EveryTime)
            Assert.Equal(nameof(AppSettings.MessageRetrievalPolicy), changed);
        var restored = JsonConvert.DeserializeObject<AppSettings>(JsonConvert.SerializeObject(settings))!;
        Assert.Equal(policy, restored.MessageRetrievalPolicy);
    }

    [Fact]
    public void OptionsDescribeAllPolicies()
    {
        Assert.Equal(new[] { "Retrieve every time", "Retrieve once per minute", "Retrieve on demand" },
            AppSettingsWindow.MessageRetrievalPolicyOptions.Select(option => option.Value));
        Assert.Equal(Enum.GetValues<MessageRetrievalPolicy>(),
            AppSettingsWindow.MessageRetrievalPolicyOptions.Select(option => option.Key));
    }
}
