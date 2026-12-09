using Deskify.Core;
using Deskify.Core.Configs;
using Deskify.Core.Input;
using Deskify.Core.Logging;
using Deskify.Core.Platform;
using Deskify.Core.Settings;
using Deskify.Modules;
using Deskify.Services;
using Deskify.Shell;
using Microsoft.UI.Xaml;

namespace Deskify;

public partial class App : Application
{
    private const string Src = "App";
    private readonly bool _startInBackground;
    private MainWindow? _window;
    private MessageWindow? _messages;
    private TrayIcon? _tray;
    private bool _exiting;

    public static new App? Current { get; private set; }
    public SettingsService Settings { get; }
    public ConfigService Configs { get; }
    public ModuleRegistry Modules { get; }
    public Deskify.Core.Tweaks.ITweakBackend Tweaks { get; } = TweakHost.CreateBackend();
    public MainWindow? Window => _window;
    public HotkeyService? Hotkeys { get; private set; }
    public Deskify.Desktop.WidgetHost? Widgets { get; private set; }
    public Deskify.Desktop.QuickLauncher? Launcher { get; private set; }
    public Deskify.Battery.BatteryHub? Battery { get; private set; }
    public Deskify.Nimbus.NimbusHost? Nimbus { get; private set; }
    public Deskify.Seasons.EffectsHost? Effects { get; private set; }

    public App(string[] args)
    {
        Current = this;
        _startInBackground = args.Contains(Autostart.BackgroundArg, StringComparer.OrdinalIgnoreCase);

        AppPaths.EnsureCreated();
        Log.Initialize(AppPaths.LogsDir);
        Log.Info(Src, $"Deskify {AppInfo.Version} starting on {WindowsVersion.FriendlyName}");

        Settings = new SettingsService(AppPaths.SettingsFile);
        Settings.Load();
        Configs = new ConfigService(Settings, AppPaths.ConfigsDir);
        try { Configs.Initialize(); }
        catch (Exception ex) { Log.Error(Src, "Configs could not be initialized.", ex); }
        Modules = ModuleRegistry.CreateDefault();

        UnhandledException += (_, e) =>
        {
            Log.Error(Src, "Unhandled UI exception.", e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Error(Src, "Unhandled exception (fatal).", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error(Src, "Unobserved task exception.", e.Exception);
            e.SetObserved();
        };

        InitializeComponent();
    }

    private IEnumerable<(string, bool, Action)> TrayEffectItems()
    {
        if (Effects is not { } fx) yield break;
        var s = fx.Read();
        var name = Deskify.Core.Seasons.SeasonCalendar.Name(Deskify.Core.Seasons.SeasonCalendar.Resolve(s, DateTime.Now));
        yield return ($"Seasonal effects ({name})", s.Enabled, () =>
            Settings.SetModule(Deskify.Core.Seasons.SeasonSettings.ModuleId, Copy(s, x => x.Enabled = !x.Enabled)));
        if (s.Enabled && s.Settle && name != "Rain") yield return (name == "Snow" ? "Clear snow" : "Clear the heaps", false, fx.ClearDrifts);
        if (s.Enabled) yield return ("Seasonal effects settings…", false, () => { ShowMainWindow(); _window?.Navigate("personalization/seasons"); });

        static Deskify.Core.Seasons.SeasonSettings Copy(Deskify.Core.Seasons.SeasonSettings s, Action<Deskify.Core.Seasons.SeasonSettings> change)
        {
            var c = System.Text.Json.JsonSerializer.Deserialize<Deskify.Core.Seasons.SeasonSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;
            change(c);
            return c;
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _messages = new MessageWindow("DeskifyMessageWindow");
        Hotkeys = new HotkeyService(_messages);
        var ui = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        try
        {
            Widgets = new Deskify.Desktop.WidgetHost(Settings);
            Widgets.OpenWidgetsPage = () => { ShowMainWindow(); _window?.Navigate("desktop/widgets"); };
            Widgets.Start();
            Launcher = new Deskify.Desktop.QuickLauncher(Hotkeys);
            Launcher.Apply(Widgets.Current.Launcher);
            var launcherJson = System.Text.Json.JsonSerializer.Serialize(Widgets.Current.Launcher);
            Settings.Settled += (_, _) => ui.TryEnqueue(() =>
            {
                var l = Widgets.Current.Launcher;
                var json = System.Text.Json.JsonSerializer.Serialize(l);
                if (json != launcherJson) { launcherJson = json; Launcher.Apply(l); }
            });
        }
        catch (Exception ex) { Log.Error(Src, "Desktop widgets could not start.", ex); }
        try
        {
            Battery = new Deskify.Battery.BatteryHub(Settings, (title, text) => Notify(title, text));
            Battery.OpenSettings = () => { ShowMainWindow(); _window?.Navigate("battery/widget"); };
            Battery.Start();
        }
        catch (Exception ex) { Log.Error(Src, "Battery Hub could not start.", ex); }

        try
        {
            if (Widgets is not null)
            {
                Nimbus = new Deskify.Nimbus.NimbusHost(Settings, Widgets.Services, Hotkeys);
                Nimbus.OpenPage = page => { ShowMainWindow(); _window?.Navigate(page); };
                Nimbus.Start();
            }
        }
        catch (Exception ex) { Log.Error(Src, "Nimbus panels could not start.", ex); }

        try
        {
            var widgets = Widgets;
            Effects = new Deskify.Seasons.EffectsHost(Settings, () => widgets?.Shapes ?? []);
            Effects.Start();
        }
        catch (Exception ex) { Log.Error(Src, "Seasonal effects could not start.", ex); }

        _window = new MainWindow(this);
        _tray = new TrayIcon("Deskify", AppInfo.IconPath, _messages)
        {
            OpenRequested = ShowMainWindow,
            ExitRequested = Exit,
            ExtraItems = TrayEffectItems,
        };
        _tray.Show();
        if (Hotkey.TryParse(Settings.Current.Behavior.OpenHotkey, out var openKey))
            SetOpenHotkey(openKey, save: false);

        var autostart = Autostart.IsEnabled();
        if (autostart != Settings.Current.Behavior.StartWithWindows)
            Settings.Update(s => s.Behavior.StartWithWindows = autostart);

        var hidden = _startInBackground || Settings.Current.Behavior.StartMinimized;
        if (!hidden) _window.ShowAndActivate();
        Log.Info(Src, hidden ? "Started in tray." : "Started.");
    }

    public void OnSecondInstance() =>
        _window?.DispatcherQueue.TryEnqueue(ShowMainWindow);

    public void ShowMainWindow() => _window?.ShowAndActivate();

    public void Notify(string title, string text) => _tray?.ShowBalloon(title, text);

    public HotkeyResult SetOpenHotkey(Hotkey? hotkey, bool save = true)
    {
        var result = Hotkeys!.Register("open-deskify", hotkey, ShowMainWindow);
        if (save && result == HotkeyResult.Ok)
            Settings.Update(s => s.Behavior.OpenHotkey = hotkey?.ToString() ?? "");
        return result;
    }

    public bool ShouldHideOnClose => !_exiting && Settings.Current.Behavior.CloseToTray;

    public new void Exit()
    {
        if (_exiting) return;
        _exiting = true;
        Log.Info(Src, "Exiting.");
        Modules.StopAll();
        Widgets?.Stop();
        Launcher?.Close();
        Battery?.Dispose();
        Nimbus?.Dispose();
        Effects?.Dispose();
        _window?.SaveWindowState();
        Hotkeys?.Dispose();
        _tray?.Dispose();
        _messages?.Dispose();
        Settings.Dispose();
        _window?.Close();
        base.Exit();
    }
}
