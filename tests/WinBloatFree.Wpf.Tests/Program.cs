using System.IO;
using System.Windows;
using System.Windows.Threading;
using WinBloatFree;
using WinBloatFree.Core;

namespace WinBloatFree.Wpf.Tests;

// Opens the real main window with a fake PC, in English and Japanese, and
// fails if a binding throws (for example a TwoWay binding to a read-only
// UiText property). This would have failed on v0.1.5.

static class Program
{
    [STAThread]
    static int Main()
    {
        var errors = new List<string>();
        Console.WriteLine("Creating Application...");
        var app = new App();
        // Loads Themes/Dark.xaml and Styles.xaml. Does not call OnStartup.
        app.InitializeComponent();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        app.DispatcherUnhandledException += (_, e) =>
        {
            errors.Add(e.Exception.GetType().Name + ": " + e.Exception.Message);
            e.Handled = true;
        };

        var catalog = TweakCatalog.LoadEmbedded();
        var dir = Path.Combine(Path.GetTempPath(), "wbf-wpf-" + Guid.NewGuid().ToString("N"));
        int code = 1;
        try
        {
            foreach (var lang in new[] { "en", "ja" })
            {
                Console.WriteLine("Loading MainWindow (" + lang + ")...");
                // Re-apply after the view model constructor, which loads the saved language.
                var vm = new MainViewModel(new StubSystem(), catalog, new HistoryStore(dir));
                Loc.Initialize(lang, lang);

                var win = new MainWindow { DataContext = vm };
                win.ShowInTaskbar = false;
                win.ShowActivated = false;
                win.WindowState = WindowState.Minimized;
                win.Show();
                win.UpdateLayout();
                PumpUntil(win.Dispatcher, DispatcherPriority.Loaded, TimeSpan.FromSeconds(20));

                if (errors.Count > 0)
                {
                    Console.WriteLine("FAIL  MainWindow bindings (" + lang + "): " + errors[0]);
                    win.Close();
                    return 1;
                }
                Console.WriteLine("  ok    MainWindow bindings (" + lang + ")");
                win.Close();
            }
            Console.WriteLine("WPF binding smoke tests passed");
            code = 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL  " + ex.GetType().Name + ": " + ex.Message);
            for (var inner = ex.InnerException; inner != null; inner = inner.InnerException)
                Console.WriteLine("  " + inner.GetType().Name + ": " + inner.Message);
            code = 1;
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { }
            try { app.Shutdown(); } catch (InvalidOperationException) { }
        }
        return code;
    }

    // Dispatcher.Invoke(ApplicationIdle) can hang: this thread is the dispatcher,
    // and a live WPF window may never go fully idle. Pump through Loaded instead,
    // which is enough for bindings to resolve, and time out if it does not.
    static void PumpUntil(Dispatcher dispatcher, DispatcherPriority priority, TimeSpan timeout)
    {
        var done = false;
        var frame = new DispatcherFrame();
        dispatcher.BeginInvoke(priority, () =>
        {
            done = true;
            frame.Continue = false;
        });
        var timer = new DispatcherTimer(DispatcherPriority.Send, dispatcher) { Interval = timeout };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
        if (!done)
            throw new TimeoutException("Dispatcher did not reach " + priority + " within " + timeout + ".");
    }
}

/// <summary>In-memory stand-in so the window can open without touching this PC.</summary>
sealed class StubSystem : ISystemAccess
{
    public SystemInfo Info { get; } = new(26200, 7171, "25H2", "Pro");

    public RegSnapshot ReadRegistry(RegHive hive, string key, string name) => RegSnapshot.Missing(false);
    public void WriteRegistry(RegHive hive, string key, string name, RegKind kind, string data) { }
    public void DeleteRegistryValue(RegHive hive, string key, string name) { }
    public void DeleteKeyIfEmpty(RegHive hive, string key) { }

    public ServiceSnapshot GetService(string name) => new(false, null, false);
    public void SetServiceStart(string name, ServiceStart start) { }
    public void StopService(string name) { }
    public void StartService(string name) { }

    public TaskSnapshot GetTask(string path) => new(false, false);
    public void SetTaskEnabled(string path, bool enabled) { }

    public void RefreshAppxInventory() { }
    public AppxSnapshot GetAppx(string pattern) => AppxSnapshot.None;
    public void RemoveAppx(string pattern) { }

    public bool IsOneDriveInstalled() => false;
    public void UninstallOneDrive() { }
    public bool ReinstallOneDrive() => false;

    public NvSnapshot GetNvidiaSetting(uint settingId) => new(false, false, null);
    public void SetNvidiaSetting(uint settingId, uint value) { }
    public void ResetNvidiaSetting(uint settingId) { }
}
