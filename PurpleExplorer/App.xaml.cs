using Avalonia.Controls.ApplicationLifetimes;
using System.ComponentModel;
using System.Reactive;
using System.Reactive.Linq;
using Avalonia.Styling;
using PurpleExplorer.Helpers.Demo;
using PurpleExplorer.Services;
using PurpleExplorer.Views;
using Splat;

namespace PurpleExplorer;

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // --demo sends every connection to the in-memory demo; otherwise only the "demo" connection string does.
        bool isDemoMode = ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { Args: { } args } &&
                          args.Contains(DemoServiceBus.CommandLineSwitch, StringComparer.OrdinalIgnoreCase);

        // A state file left in the current directory by an earlier version is offered for migration before anything
        // loads, so the rest of startup reads the state from the application data folder.
        if (!isDemoMode &&
            ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
            AppStateLocation.IsLegacyMigrationAvailable())
            _ = OfferLegacyAppStateMigrationThenInitialize(desktop);
        else
            InitializeApplication(isDemoMode);

        base.OnFrameworkInitializationCompleted();
    }

    private async Task OfferLegacyAppStateMigrationThenInitialize(IClassicDesktopStyleApplicationLifetime desktop)
    {
        // The dialog is the only window at this point; keep the app alive when it closes.
        ShutdownMode shutdownMode = desktop.ShutdownMode;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            switch (await MessageBoxHelper.ConfirmMovingLegacyAppState(AppStateLocation.LegacyFilePath, AppStateLocation.FilePath))
            {
                case true:
                    await MoveLegacyAppState();
                    break;
                case false:
                    // Record the choice right away, so the offer does not come back if the app exits uncleanly.
                    CreateEmptyAppStateFile();
                    break;
                default:
                    // Closed without a choice (or the app is quitting): leave both locations untouched and exit.
                    desktop.Shutdown();
                    return;
            }

            InitializeApplication(isDemoMode: false);
            desktop.MainWindow?.Show();
        }
        catch (Exception ex)
        {
            // This task is not awaited; without this, a failure would leave the app running with no window.
            Console.WriteLine($"Error during startup: {ex}");
            try
            {
                await MessageBoxHelper.ShowStartupError($"PurpleExplorer could not start:\n{ex.Message}");
            }
            catch (Exception dialogEx)
            {
                Console.WriteLine($"Error showing the startup error: {dialogEx.Message}");
            }

            desktop.Shutdown(1);
        }
        finally
        {
            desktop.ShutdownMode = shutdownMode;
        }
    }

    private static async Task MoveLegacyAppState()
    {
        try
        {
            AppStateLocation.MoveLegacyFile();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error moving {AppStateLocation.LegacyFilePath}: {ex.Message}");
            // A partial move (e.g. the backup failed, or a cross-volume move copied but could not delete) still leaves
            // a usable state file in the application data folder.
            string outcome = File.Exists(AppStateLocation.FilePath)
                ? $"""
                  The settings file was copied to {AppStateLocation.FilePath} and is used from there; remove any leftover files from the current directory yourself.
                  """
                : $"""
                  PurpleExplorer starts with a new, empty settings file. Your existing settings are still in {AppStateLocation.LegacyFilePath}; move it to {AppStateLocation.FilePath} while PurpleExplorer is closed to use them.
                  """;
            await MessageBoxHelper.ShowStartupError(
                $"Could not move {AppStateLocation.LegacyFilePath} to {AppStateLocation.FilePath}:\n{ex.Message}\n\n{outcome}");
        }
    }

    private static void CreateEmptyAppStateFile()
    {
        try
        {
            AppStateLocation.EnsureFolderExists();
            new NewtonsoftJsonSuspensionDriver(AppStateLocation.FilePath).SaveState(new AppState()).Wait();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error creating {AppStateLocation.FilePath}: {ex.Message}");
        }
    }

    private void InitializeApplication(bool isDemoMode)
    {
        AutoSuspendHelper suspension = new(ApplicationLifetime!);
        ISuspensionDriver suspensionDriver;
        if (isDemoMode)
        {
            // Demo mode shows the default settings and never overwrites the user's state file.
            suspensionDriver = new TransientSuspensionDriver();
        }
        else
        {
            try
            {
                AppStateLocation.EnsureFolderExists();
            }
            catch (Exception ex)
            {
                // Like other load/save failures, this is not fatal: the app runs with defaults and save errors are logged.
                Console.WriteLine($"Error creating the folder for {AppStateLocation.FilePath}: {ex.Message}");
            }

            suspensionDriver = new NewtonsoftJsonSuspensionDriver(AppStateLocation.FilePath);
        }

        RxApp.SuspensionHost.CreateNewAppState = () => new AppState();
        RxApp.SuspensionHost.SetupDefaultSuspendResume(suspensionDriver);
        suspension.OnFrameworkInitializationCompleted();
        var state = RxApp.SuspensionHost.GetAppState<AppState>();
        state.AppSettings.WhenAnyValue(settings => settings.Theme)
            .Subscribe(theme =>
            {
                RequestedThemeVariant = theme switch
                {
                    ThemePreference.Dark => ThemeVariant.Dark,
                    ThemePreference.Light => ThemeVariant.Light,
                    _ => ThemeVariant.Default
                };
            });
        state.AppSettings.WhenAnyValue(settings => settings.Scrollbars)
            .Subscribe(scrollbars => Resources["ScrollbarsAllowAutoHide"] = scrollbars != ScrollbarPreference.FullSize);

        Locator.CurrentMutable.RegisterLazySingleton(() => state, typeof(IAppState));
        Locator.CurrentMutable.RegisterConstant(suspensionDriver, typeof(ISuspensionDriver));
        // Persist every settings change; throttled so continuous changes (e.g. dragging the topic list splitter)
        // result in one write.
        Observable.FromEventPattern<PropertyChangedEventHandler, PropertyChangedEventArgs>(
                handler => state.AppSettings.PropertyChanged += handler,
                handler => state.AppSettings.PropertyChanged -= handler)
            .Throttle(TimeSpan.FromMilliseconds(500))
            .SelectMany(_ => suspensionDriver.SaveState(state).Catch(Observable.Return(Unit.Default)))
            .Subscribe();
        var appViewModel = new AppViewModel(state);
        Locator.CurrentMutable.RegisterConstant(appViewModel);
        var demoServiceBus = new DemoServiceBus();
        if (isDemoMode)
        {
            Locator.CurrentMutable.Register(
                () => new DemoTopicHelper(demoServiceBus, state.AppSettings),
                typeof(ITopicHelper));
            Locator.CurrentMutable.Register(
                () => new DemoQueueHelper(demoServiceBus, state.AppSettings),
                typeof(IQueueHelper));
        }
        else
        {
            Locator.CurrentMutable.Register(
                () => new DemoAwareTopicHelper(
                    new TopicHelper(state.AppSettings),
                    new DemoTopicHelper(demoServiceBus, state.AppSettings)),
                typeof(ITopicHelper));
            Locator.CurrentMutable.Register(
                () => new DemoAwareQueueHelper(
                    new QueueHelper(state.AppSettings),
                    new DemoQueueHelper(demoServiceBus, state.AppSettings)),
                typeof(IQueueHelper));
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // The macOS application menu (App.xaml) binds against the application's DataContext.
            DataContext = appViewModel;
            ServiceBusConnectionString? startupConnection = null;
            if (isDemoMode)
                startupConnection = new ServiceBusConnectionString { ConnectionString = DemoServiceBus.DefaultConnectionString };
            else if (state.AppSettings.StartupConnection == StartupConnectionPreference.ConnectToOnlySavedConnection &&
                     state.SavedConnectionStrings is [var savedConnection] &&
                     !string.IsNullOrWhiteSpace(savedConnection?.ConnectionString))
                startupConnection = savedConnection;

            var mainWindowViewModel = new MainWindowViewModel { IsDemoMode = isDemoMode };
            var mainWindow = new MainWindow
            {
                DataContext = mainWindowViewModel,
                PromptForConnectionOnOpen = startupConnection == null
            };
            desktop.MainWindow = mainWindow;
            mainWindow.Opened += ConnectOnOpen;

            async void ConnectOnOpen(object? sender, EventArgs e)
            {
                mainWindow.Opened -= ConnectOnOpen;
                if (startupConnection == null) return;

                if (isDemoMode)
                    mainWindowViewModel.LoggingService.Log(
                        "Demo mode: showing in-memory sample data. No Service Bus connection is made, and demo changes are discarded on exit.");
                await mainWindowViewModel.Connect(startupConnection);
            }
        }
    }
}
