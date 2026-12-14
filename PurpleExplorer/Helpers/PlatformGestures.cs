using Avalonia.Input;

namespace PurpleExplorer.Helpers;

/// <summary>
/// Platform-specific key gestures for menu items, complementing the ones Avalonia exposes on
/// <see cref="TextBox"/> (e.g. <see cref="TextBox.CopyGesture"/>). Cmd on macOS, Ctrl elsewhere.
/// </summary>
public static class PlatformGestures
{
    public static KeyGesture? SelectAll =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.SelectAll.FirstOrDefault();
}
