using Splat;

namespace PurpleExplorer.ViewModels;

public class ConnectionStringWindowViewModel : DialogViewModelBase
{
    private string? _connectionString;
    private bool _useManagedIdentity;
    private bool _showConnectionString;

    public ConnectionStringWindowViewModel(IAppState? appState = null)
    {
        IAppState appState1 = appState ?? Locator.Current.GetService<IAppState>()!;
        SavedConnectionStrings = appState1.SavedConnectionStrings;
        SecureConnectionDisplay = appState1.AppSettings.SecureConnectionDisplay;
        _showConnectionString = !SecureConnectionDisplay;
    }

    public ObservableCollection<ServiceBusConnectionString> SavedConnectionStrings { get; set; }

    public bool SecureConnectionDisplay { get; }

    public bool ShowConnectionString
    {
        get => _showConnectionString;
        set
        {
            this.RaiseAndSetIfChanged(ref _showConnectionString, value);
            this.RaisePropertyChanged(nameof(ConnectionStringPasswordChar));
        }
    }

    public char ConnectionStringPasswordChar => ShowConnectionString ? '\0' : '●';

    public string? ConnectionString
    {
        get => _connectionString;
        set => this.RaiseAndSetIfChanged(ref _connectionString, value);
    }

    public bool UseManagedIdentity
    {
        get => _useManagedIdentity;
        set => this.RaiseAndSetIfChanged(ref _useManagedIdentity, value);
    }
}
