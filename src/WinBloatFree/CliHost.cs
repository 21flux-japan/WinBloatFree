using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using WinBloatFree.Core;
using WinBloatFree.Platform;

namespace WinBloatFree;

/// <summary>
/// Attaches to the parent console so a WPF exe can print command-line output,
/// then runs the same engine and history path as the graphical app.
/// </summary>
static class CliHost
{
    const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetConsoleOutputCP(uint wCodePageId);

    public static int Run(string[] args, string appVersion)
    {
        AttachConsole(AttachParentProcess);
        try { SetConsoleOutputCP(65001); } catch { /* older consoles can ignore this */ }

        using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
        using var stderr = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
        Console.SetOut(stdout);
        Console.SetError(stderr);

        int code = CliExit.Failed;
        try
        {
            var parsed = CliArgs.Parse(args);
            var catalog = TweakCatalog.LoadEmbedded();
            var errors = CatalogValidator.Validate(catalog);
            if (errors.Count > 0 && !parsed.Help)
            {
                Console.Out.WriteLine("The built-in tweak list has problems:");
                foreach (var err in errors) Console.Out.WriteLine(err);
                return CliExit.Failed;
            }

            var settings = AppSettings.Load();
            Loc.Initialize(settings.Language, CultureInfo.CurrentUICulture.Name);

            bool isAdmin;
            using (var id = WindowsIdentity.GetCurrent())
                isAdmin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);

            var store = new HistoryStore(HistoryStore.DefaultDirectory());
            code = CliRunner.Run(parsed, catalog, new WindowsSystem(), store, isAdmin, Console.Out, appVersion, CreateRestorePoint);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Unexpected error: " + ex.Message);
            code = CliExit.Failed;
        }
        finally
        {
            Console.Out.WriteLine();
            Console.Out.Flush();
            Console.Error.Flush();
        }
        return code;
    }

    static string? CreateRestorePoint(string description)
    {
        if (!RestorePoint.IsAvailable()) return "System Restore is not available on this PC.";
        if (!RestorePoint.IsEnabled())
        {
            var err = RestorePoint.Enable();
            if (err is not null) return err;
        }
        return RestorePoint.Create(description);
    }
}
