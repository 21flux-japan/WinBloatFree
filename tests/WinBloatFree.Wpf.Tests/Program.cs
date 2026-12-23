using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinBloatFree.Platform;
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
                    return 1;
                }
                Console.WriteLine("  ok    MainWindow bindings (" + lang + ")");
            }
            Console.WriteLine("WPF binding smoke tests passed");

            var shotDir = Environment.GetEnvironmentVariable("WBF_SCREENSHOT_DIR");
            if (!string.IsNullOrWhiteSpace(shotDir))
            {
                Screenshots.CaptureAll(app, catalog, shotDir, errors);
                if (errors.Count > 0)
                {
                    Console.WriteLine("FAIL  screenshots: " + errors[0]);
                    return 1;
                }
            }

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
            Console.WriteLine(ex.StackTrace);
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

/// <summary>
/// Renders the real main window off screen, with the real Windows state of this PC,
/// and saves PNG screenshots of each view in English and Japanese.
/// </summary>
static class Screenshots
{
    const int Width = 1280, Height = 800, Scale = 2;

    public static void CaptureAll(App app, TweakCatalog catalog, string outDir, List<string> errors)
    {
        Directory.CreateDirectory(outDir);
        foreach (var lang in new[] { "en", "ja" })
        {
            var suffix = lang == "en" ? "" : "-ja";
            Loc.Initialize(lang, lang);
            var vm = new MainViewModel(new WindowsSystem(), catalog, new HistoryStore(HistoryStore.DefaultDirectory()));
            if (vm.LanguagePreference != lang) vm.LanguagePreference = lang;
            Loc.Initialize(lang, lang);

            Console.WriteLine("  screenshots: detecting (" + lang + ")"); Console.Out.Flush();
            WaitFor(vm.DetectAllAsync());
            vm.SetPresetCommand.Execute("Recommended");
            Console.WriteLine("  screenshots: detected"); Console.Out.Flush();
            Console.WriteLine("  screenshots: last shutdown code " + (App.LastShutdownCode?.ToString() ?? "none")); Console.Out.Flush();
            Console.WriteLine("  screenshots: last fatal " + (App.LastFatal ?? "none")); Console.Out.Flush();
            SeedHistory();

            // Do not Show(): a shown window on the runner laid out smaller and transparent.
            // Render the window content instead. Bindings that look up the Window ancestor
            // (History buttons and the Details header) do not resolve then, so fill those
            // labels with the same localized strings afterwards.
            var win = new MainWindow { DataContext = vm };
            var root = (FrameworkElement)win.Content;
            root.DataContext = vm;
            if (root is Panel panel) panel.SetResourceReference(Panel.BackgroundProperty, "WindowBackground");
            Layout(root);
            Console.WriteLine("  screenshots: window ready"); Console.Out.Flush();

            void Show(string id)
            {
                var c = vm.Categories.First(x => x.Id == id);
                vm.SelectCategoryCommand.Execute(c);
            }

            UseDarkTheme();
            Show("telemetry");
            Save(root, Path.Combine(outDir, "01-main" + suffix + ".png"));

            UseDarkTheme();
            Show("updates");
            Save(root, Path.Combine(outDir, "02-updates" + suffix + ".png"));

            UseDarkTheme();
            Show("telemetry");
            if (vm.OpenReviewCommand.CanExecute(null)) vm.OpenReviewCommand.Execute(null);
            else throw new InvalidOperationException("Review could not be opened (" + lang + ").");
            Layout(root);
            DumpReview(root);
            Save(root, Path.Combine(outDir, "03-review" + suffix + ".png"));
            DumpReview(root);
            vm.CloseReviewCommand.Execute(null);

            UseDarkTheme();
            vm.ShowHistoryCommand.Execute(null);
            Layout(root);
            foreach (var ex in Find<Expander>(root)) ex.IsExpanded = true;
            Save(root, Path.Combine(outDir, "04-history" + suffix + ".png"));

            UseDarkTheme();
            Show("telemetry");
            vm.OpenAboutCommand.Execute(null);
            Save(root, Path.Combine(outDir, "05-about" + suffix + ".png"));
            vm.CloseAboutCommand.Execute(null);

            UseDarkTheme();
            Show("performance");
            Save(root, Path.Combine(outDir, "06-performance" + suffix + ".png"));

        }
    }

    static void Layout(FrameworkElement root)
    {
        root.Measure(new Size(Width, Height));
        root.Arrange(new Rect(0, 0, Width, Height));
        root.UpdateLayout();
        root.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        root.UpdateLayout();
    }

    static void Save(FrameworkElement root, string path)
    {
        foreach (var ex in Find<Expander>(root)) ex.IsExpanded = true;
        Layout(root);
        FillAncestorBoundLabels(root);
        Layout(root);
        var bmp = new RenderTargetBitmap(Width * Scale, Height * Scale, 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bmp.Render(root);
        // Fail on a blank or nearly blank capture.
        var pixels = new byte[Width * Scale * Height * Scale * 4];
        bmp.CopyPixels(pixels, Width * Scale * 4, 0);
        var colors = new HashSet<int>();
        for (int i = 0; i < pixels.Length && colors.Count < 50; i += 4 * 37)
            colors.Add(pixels[i] | (pixels[i + 1] << 8) | (pixels[i + 2] << 16));
        if (colors.Count < 20) throw new InvalidOperationException("Screenshot looks blank: " + Path.GetFileName(path));

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        encoder.Save(fs);
        Console.WriteLine("  ok    screenshot " + Path.GetFileName(path) + " (" + colors.Count + "+ colors)");
        Console.Out.Flush();
    }

    static void FillAncestorBoundLabels(FrameworkElement root)
    {
        var undo = Loc.Get("btn.undoThisRun");
        var store = Loc.Get("btn.getFromStore");
        var details = Loc.Get("label.details");
        foreach (var b in Find<Button>(root))
        {
            if (b.Content is not null && !(b.Content is string s && s.Length == 0)) continue;
            var tip = b.ToolTip as string;
            if (tip is not null && tip.StartsWith("ms-windows-store:", StringComparison.OrdinalIgnoreCase)) b.Content = store;
            else if (FindAncestor<ScrollViewer>(b) is ScrollViewer sv && sv.Visibility == Visibility.Visible && IsHistoryScroll(sv)) b.Content = undo;
        }
        foreach (var tb in Find<TextBlock>(root))
        {
            if (!string.IsNullOrEmpty(tb.Text)) continue;
            if (FindAncestor<Expander>(tb) is not null && FindAncestor<ScrollViewer>(tb) is ScrollViewer sv && sv.Visibility == Visibility.Visible && IsHistoryScroll(sv)) tb.Text = details;
        }
    }

    static void DumpReview(DependencyObject root)
    {
        foreach (var ic in Find<ItemsControl>(root))
        {
            if (ic.ItemsSource is not System.Collections.IEnumerable src) continue;
            var items = src.Cast<object>().ToList();
            if (items.Count == 0 || items[0].GetType().Name is not ("ReviewGroup" or "ReviewItem")) continue;
            Console.WriteLine($"  review dump: {ic.GetType().Name} src={items.Count} items={ic.Items.Count} containers={ic.ItemContainerGenerator.Items.Count} vis={ic.IsVisible} size={ic.ActualWidth}x{ic.ActualHeight} children={VisualTreeHelper.GetChildrenCount(ic)}");
            foreach (var g in items.Take(3))
                Console.WriteLine("    group " + string.Join(" ", g.GetType().GetProperties().Where(pr => pr.PropertyType == typeof(string) || pr.PropertyType == typeof(bool)).Select(pr => pr.Name + "=" + pr.GetValue(g))));
        }
        foreach (var ex in Find<Expander>(root).Take(6))
            Console.WriteLine($"  expander expanded={ex.IsExpanded} vis={ex.IsVisible} size={ex.ActualWidth}x{ex.ActualHeight} header={Describe(ex.Header)}");
        Console.Out.Flush();
    }

    static string Describe(object? o) => o switch
    {
        null => "null",
        string s => s,
        TextBlock tb => "TextBlock '" + tb.Text + "' inlines=" + tb.Inlines.Count + " fg=" + tb.Foreground + " vis=" + tb.Visibility,
        _ => o.GetType().Name,
    };

    static void UseDarkTheme() => App.ApplyTheme(true);

    // The history list is the only ScrollViewer whose items contain an "Undo this run" button.
    static bool IsHistoryScroll(ScrollViewer sv) => sv.Name.Length == 0 && Find<Expander>(sv).Any();

    static T? FindAncestor<T>(DependencyObject start) where T : DependencyObject
    {
        var current = LogicalTreeHelper.GetParent(start) ?? VisualTreeHelper.GetParent(start);
        while (current is not null)
        {
            if (current is T match) return match;
            current = LogicalTreeHelper.GetParent(current) ?? VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    static void WaitFor(Task task)
    {
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        if (!task.IsCompleted) Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

    static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) yield return t;
            foreach (var x in Find<T>(child)) yield return x;
        }
    }

    /// <summary>Adds one finished sample run if this PC has no history yet, so the History view is not empty.</summary>
    static void SeedHistory()
    {
        var store = new HistoryStore(HistoryStore.DefaultDirectory());
        if (store.LoadAll().Count > 0) return;
        var started = new DateTimeOffset(2026, 12, 20, 14, 12, 0, TimeSpan.Zero);
        var run = new RunRecord
        {
            Id = started.ToString("yyyyMMdd-HHmmss"),
            StartedAt = started,
            FinishedAt = started.AddSeconds(40),
            Windows = "Windows 11",
            AppVersion = MainViewModel.AppVersion,
            RestorePointCreated = true,
            TweakIds = new List<string> { "telemetry.diagnostic-data", "telemetry.diagtrack", "apps.bing-news", "copilot.app", "performance.hags" },
        };
        run.Entries.Add(new BackupEntry { TweakId = "telemetry.diagnostic-data", TweakName = "Disable diagnostic data", Type = ActionType.Registry, Target = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection", Result = EntryResult.Changed });
        run.Entries.Add(new BackupEntry { TweakId = "telemetry.diagtrack", TweakName = "Disable Connected User Experiences and Telemetry", Type = ActionType.Service, Target = "Service: DiagTrack. Startup type: Automatic -> Disabled", Result = EntryResult.Changed });
        run.Entries.Add(new BackupEntry
        {
            TweakId = "apps.bing-news", TweakName = "Remove Microsoft News", Type = ActionType.Appx, Target = "Removed for all users", Result = EntryResult.Changed,
            PreviousAppx = new AppxSnapshot(true, false, new[] { "Microsoft.BingNews" }, new[] { "Microsoft.BingNews_8wekyb3d8bbwe" }),
        });
        run.Entries.Add(new BackupEntry
        {
            TweakId = "copilot.app", TweakName = "Remove the Copilot app", Type = ActionType.Appx, Target = "Removed for all users", Result = EntryResult.Changed,
            PreviousAppx = new AppxSnapshot(true, false, new[] { "Microsoft.Copilot" }, new[] { "Microsoft.Copilot_8wekyb3d8bbwe" }),
        });
        run.Entries.Add(new BackupEntry { TweakId = "performance.hags", TweakName = "Turn off hardware-accelerated GPU scheduling", Type = ActionType.Registry, Target = @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers HwSchMode: 2 -> 1", Result = EntryResult.Changed });
        store.Save(run);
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
