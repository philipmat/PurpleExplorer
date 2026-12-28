namespace PurpleExplorer.Helpers;

public static class ModalWindowHelper
{
    public static async Task ShowModalWindow<T>(ViewModelBase viewModel, Action<T>? configure = null)
        where T : Window, new()
    {
        Window? owner = WindowHelper.GetDialogOwner();

        if (owner == null) return;
        var window = new T
        {
            DataContext = viewModel
        };

        configure?.Invoke(window);
        await window.ShowDialog(owner);
    }

    public static async Task<TVm?> ShowModalWindow<TW, TVm>(ViewModelBase viewModel)
        where TW : Window, new() where TVm : ViewModelBase
    {
        Window? owner = WindowHelper.GetDialogOwner();

        if (owner == null) return null;

        var window = new TW
        {
            DataContext = viewModel
        };

        await window.ShowDialog(owner);
        // focus the window so the key bindings of that window work
        window.Focus();
        return window.DataContext as TVm;
    }
}
