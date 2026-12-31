using Newtonsoft.Json;
using PurpleExplorer.Models;
using Xunit;

namespace PurpleExplorer.Tests;

public class MessageColumnTests
{
    [Fact]
    public void OlderSettingsKeepOriginalGridOrders()
    {
        var settings = JsonConvert.DeserializeObject<AppSettings>("{}")!;

        Assert.Equal(["SequenceNumber", "MessageId", "Content", "Subject", "Size", "DeliveryCount", "EnqueueTimeUtc"],
            settings.ActiveMessageColumns.Select(c => c.Id));
        Assert.Equal(["SequenceNumber", "MessageId", "EnqueueTimeUtc", "DeadLetterReason", "Subject", "Size",
            "DeliveryCount", "Content"], settings.DlqMessageColumns.Select(c => c.Id));
        Assert.All(settings.ActiveMessageColumns.Concat(settings.DlqMessageColumns), c => Assert.True(c.IsVisible));
    }

    [Fact]
    public void BothLayoutsSurviveStateRoundTrip()
    {
        var state = new AppState();
        state.AppSettings.ActiveMessageColumns = [new("Content", false), new("MessageId")];
        state.AppSettings.DlqMessageColumns = [new("DeadLetterReason"), new("Size", false)];
        var serializer = new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.All };

        string json = JsonConvert.SerializeObject(state, serializer);
        var restored = JsonConvert.DeserializeObject<AppState>(json, serializer)!.AppSettings;

        Assert.Equal(state.AppSettings.ActiveMessageColumns, restored.ActiveMessageColumns);
        Assert.Equal(state.AppSettings.DlqMessageColumns, restored.DlqMessageColumns);
        Assert.DoesNotContain("\"Title\"", json);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ResetOnlyChangesSelectedGrid(bool dlq)
    {
        var settings = new AppSettings();
        settings.SetMessageColumns(!dlq, [new("Size", false)]);
        var other = settings.GetMessageColumns(!dlq);
        var original = settings.GetMessageColumns(dlq);
        settings.SetMessageColumns(dlq, [new("Content", false)]);

        Assert.PropertyChanged(settings, dlq ? nameof(settings.DlqMessageColumns) : nameof(settings.ActiveMessageColumns),
            () => settings.ResetMessageColumns(dlq));
        Assert.Equal(original, settings.GetMessageColumns(dlq));
        Assert.Equal(other, settings.GetMessageColumns(!dlq));
    }

    [Fact]
    public void UnknownAndDuplicateColumnsAreDroppedAndMissingColumnsAppended()
    {
        var settings = new AppSettings
        {
            ActiveMessageColumns = [new("Size", false), new("DeadLetterReason"), new("Size"), new("MessageId")]
        };

        Assert.Equal(new MessageColumn("Size", false), settings.ActiveMessageColumns[0]);
        Assert.Equal(["Size", "MessageId", "SequenceNumber", "Content", "Subject", "DeliveryCount", "EnqueueTimeUtc"],
            settings.ActiveMessageColumns.Select(c => c.Id));
    }

    [Fact]
    public void SavedLabelColumnBecomesSubjectInPlace()
    {
        var settings = JsonConvert.DeserializeObject<AppSettings>("""
            {
              "ActiveMessageColumns": [{ "Id": "Size" }, { "Id": "Label", "IsVisible": false }],
              "DlqMessageColumns": [{ "Id": "Label", "IsVisible": false }]
            }
            """)!;

        Assert.Equal(new MessageColumn("Subject", false), settings.ActiveMessageColumns[1]);
        Assert.Equal(new MessageColumn("Subject", false), settings.DlqMessageColumns[0]);
    }

    [Fact]
    public void InvalidLayoutsCannotLeaveGridEmpty()
    {
        var settings = new AppSettings();
        settings.ActiveMessageColumns = settings.ActiveMessageColumns.Select(c => c with { IsVisible = false }).ToArray();
        settings.DlqMessageColumns = [null!, new(null!)];

        Assert.Contains(settings.ActiveMessageColumns, c => c.IsVisible);
        Assert.Contains(settings.DlqMessageColumns, c => c.IsVisible);
    }
}
