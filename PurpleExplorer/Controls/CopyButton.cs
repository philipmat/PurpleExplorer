using Avalonia.Automation;
using Avalonia.Input.Platform;
using Avalonia.Threading;

namespace PurpleExplorer.Controls;

/// <summary>
/// Small icon button that copies <see cref="Text"/> to the clipboard in full, briefly showing a check mark as confirmation.
/// Hidden while <see cref="Text"/> is empty (see CommonStyles.xaml).
/// </summary>
public sealed class CopyButton : Button
{
    private const string CopyIcon = "fa-copy";
    private const string CopiedIcon = "fa-check";

    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<CopyButton, string?>(nameof(Text));

    private static readonly TimeSpan ConfirmationDuration = TimeSpan.FromSeconds(1.5);

    private readonly Icon _icon = new() { Value = CopyIcon };
    private readonly DispatcherTimer _resetTimer = new() { Interval = ConfirmationDuration };

    public CopyButton()
    {
        Classes.Add("copyButton");
        Content = _icon;
        ToolTip.SetTip(this, "Copy");
        AutomationProperties.SetName(this, "Copy");
        _resetTimer.Tick += (_, _) =>
        {
            _resetTimer.Stop();
            _icon.Value = CopyIcon;
        };
    }

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(Button);

    protected override async void OnClick()
    {
        base.OnClick();

        if (string.IsNullOrEmpty(Text) || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;

        await clipboard.SetTextAsync(Text);
        _icon.Value = CopiedIcon;
        _resetTimer.Stop();
        _resetTimer.Start();
    }
}
