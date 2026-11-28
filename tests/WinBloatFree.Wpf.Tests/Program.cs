using System.IO;
using System.Windows;
using WinBloatFree;
using WinBloatFree.Core;

namespace WinBloatFree.Wpf.Tests;

// Loads the main window with a fake PC, in English and Japanese, and
// fails if a binding throws (for example a TwoWay binding to a read-only
// UiText property). This would have failed on v0.1.5.
// Also checks that a fatal startup exception shows a message once and
// shuts the process down, which would have caught the v0.1.5 leftover process.

static class Program
{
    [STAThread]
    static int Main()
    {
        var shown = new List<string>();
        var exits = new List<int>();
        App.ShowFatalMessage = msg => shown.Add(msg);
        App.ExitProcess = code => exits.Add(code);

        var errors = new List<string>();
        Console.WriteLine("Creating Application...");
        var app = new App();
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
                Console.Out.Flush();
                // Re-apply after the view model constructor, which loads the saved language.
                var vm = new MainViewModel(new StubSystem(), catalog, new HistoryStore(dir));
                Loc.Initialize(lang, lang);
                Console.WriteLine("  view model ready");
                Console.Out.Flush();

                // Do not Show(): on a CI runner that can hang waiting for a window station.
                // Setting DataContext and measuring is enough for bindings to resolve,
                // including the TwoWay-on-read-only crash from v0.1.5.
                var win = new MainWindow();
                Console.WriteLine("  window constructed");
                Console.Out.Flush();
                win.DataContext = vm;
                win.Width = 1280;
                win.Height = 800;
                win.ApplyTemplate();
                win.Measure(new Size(1280, 800));
                win.Arrange(new Rect(0, 0, 1280, 800));
                win.UpdateLayout();
                Console.WriteLine("  layout done");
                Console.Out.Flush();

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

            shown.Clear();
            exits.Clear();
            var crash = new InvalidOperationException("A TwoWay or OneWayToSource binding cannot work on the read-only property 'HistorySavedIn'");
            App.Die(crash, 1);
            App.Die(new InvalidOperationException("second error should not be shown"), 1);
            if (shown.Count != 1)
            {
                Console.WriteLine("FAIL  fatal error should show a message once, shown " + shown.Count);
                return 1;
            }
            if (shown[0].IndexOf("HistorySavedIn", StringComparison.Ordinal) < 0)
            {
                Console.WriteLine("FAIL  fatal message was missing the exception text: " + shown[0]);
                return 1;
            }
            if (exits.Count == 0 || exits[0] != 1 || App.LastShutdownCode != 1)
            {
                Console.WriteLine("FAIL  fatal error should shut down and exit with a nonzero code");
                return 1;
            }
            Console.WriteLine("  ok    Fatal exception shuts the app down");
            Console.WriteLine("WPF tests passed");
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
