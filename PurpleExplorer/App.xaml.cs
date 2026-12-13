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
        var appStatePath = "appstate.json";
        /* probably fixed with d009705, but leaving this here as a workaround if it shows up again
        if (!File.Exists(appStatePath))
        {
            if (File.Exists("appstate.json.backup"))
            {
               File.Copy("appstate.json.backup", "appstate.json");
            }
            else
            {
                File.Create(appStatePath).Close();
            }
        }
        //*/

        AutoSuspendHelper suspension = new(ApplicationLifetime!);
        var suspensionDriver = new NewtonsoftJsonSuspensionDriver(appStatePath);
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
        // --demo sends every connection to the in-memory demo; otherwise only the "demo" connection string does.
        bool isDemoMode = ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { Args: { } args } &&
                          args.Contains(DemoServiceBus.CommandLineSwitch, StringComparer.OrdinalIgnoreCase);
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

        base.OnFrameworkInitializationCompleted();
    }
}
