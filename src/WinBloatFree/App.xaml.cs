using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using WinBloatFree.Core;
using WinBloatFree.Platform;

namespace WinBloatFree;

public partial class App : Application
{
    // Replaced in tests so a fatal error can be asserted without killing the test host
    // or hanging on a message box.
    internal static Action<string> ShowFatalMessage = msg =>
        MessageBox.Show(msg, "WinBloatFree", MessageBoxButton.OK, MessageBoxImage.Warning);
    internal static Action<int> ExitProcess = Environment.Exit;
    internal static int? LastShutdownCode;
    internal static string? LastFatal;

    static int _fatal;
    static int _hooks;

    public App()
    {
        HookFatalHandlers();
        InitializeComponent();
    }

    static void HookFatalHandlers()
    {
        if (Interlocked.Exchange(ref _hooks, 1) != 0) return;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Die(e.ExceptionObject as Exception ?? new InvalidOperationException(e.ExceptionObject?.ToString() ?? "Unhandled error"), 1);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            Die(e.Exception, 1);
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandled;
        // Stay on OnExplicitShutdown until the main window is shown, so a
        // startup failure cannot leave a process running with no window.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        try
        {
            if (CliArgs.IsCli(e.Args))
            {
                int code = CliHost.Run(e.Args, MainViewModel.AppVersion);
                End(code);
                return;
            }

            base.OnStartup(e);

            var settings = AppSettings.Load();
            Loc.Initialize(settings.Language, CultureInfo.CurrentUICulture.Name);
            var culture = new CultureInfo(Loc.IsJapanese ? "ja-JP" : "en-US");
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            var catalog = TweakCatalog.LoadEmbedded();
            var errors = CatalogValidator.Validate(catalog);
            if (errors.Count > 0)
            {
                ShowFatalMessage(Loc.Get("catalog.error", string.Join("\n", errors.Take(10))));
                End(1);
                return;
            }

            var vm = new MainViewModel(new WindowsSystem(), catalog, new HistoryStore(HistoryStore.DefaultDirectory()));
            vm.IsDark = !SystemUsesLightTheme();
            ApplyTheme(vm.IsDark);
            var win = new MainWindow { DataContext = vm };
            MainWindow = win;
            win.Show();
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            _ = vm.DetectAllAsync();
        }
        catch (Exception ex)
        {
            Die(ex, 1);
        }
    }

    void OnDispatcherUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        Die(e.Exception, 1);
    }

    /// <summary>
    /// Shows the error once, then shuts the process down fully so a crashed
    /// copy cannot stay running and lock the exe.
    /// </summary>
    internal static void Die(Exception ex, int code)
    {
        LastFatal = ex.ToString();
        if (Interlocked.Exchange(ref _fatal, 1) != 0)
        {
            try { ExitProcess(code); } catch (Exception) { }
            return;
        }

        void Report()
        {
            try { ShowFatalMessage(UnexpectedText(ex)); } catch (Exception) { }
            End(code);
        }

        try
        {
            var dispatcher = Current?.Dispatcher;
            if (dispatcher is not null && !dispatcher.CheckAccess())
                dispatcher.Invoke(Report);
            else
                Report();
        }
        catch (Exception)
        {
            try { ExitProcess(code); } catch (Exception) { }
        }
    }

    static void End(int code)
    {
        LastShutdownCode = code;
        try
        {
            if (Current is not null)
            {
                Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Current.Shutdown(code);
            }
        }
        catch (Exception) { }
        try { ExitProcess(code); } catch (Exception) { }
    }

    static string UnexpectedText(Exception ex)
    {
        var detail = ex.Message;
        if (string.IsNullOrWhiteSpace(detail)) detail = ex.GetType().Name;
        try { return Loc.Get("error.unexpected", detail); }
        catch (Exception) { return "Unexpected error: " + detail; }
    }

    static bool SystemUsesLightTheme()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("AppsUseLightTheme") is int v && v == 1;
    }

    /// <summary>Swaps the color dictionary. Every brush is used through DynamicResource, so the UI updates live.</summary>
    public static void ApplyTheme(bool dark)
    {
        if (Current is null) return;
        var dicts = Current.Resources.MergedDictionaries;
        var theme = new ResourceDictionary { Source = new Uri("pack://application:,,,/WinBloatFree;component/" + (dark ? "Themes/Dark.xaml" : "Themes/Light.xaml"), UriKind.Absolute) };
        dicts[0] = theme;
        if (Current.MainWindow is MainWindow w) w.UpdateDarkTitleBar(dark);
    }
}
