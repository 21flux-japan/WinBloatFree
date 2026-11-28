using System.Globalization;
namespace WinBloatFree.Core;

/// <summary>Exit codes for command-line mode. Documented in /? and the README.</summary>
public static class CliExit
{
    public const int Ok = 0;
    public const int Failed = 1;
    public const int NotAdmin = 2;
    public const int BadArgs = 3;
    public const int BadProfile = 4;
    public const int NothingToUndo = 5;
}

public sealed class CliArgs
{
    public bool Help { get; init; }
    public bool List { get; init; }
    public bool Apply { get; init; }
    public bool Silent { get; init; }
    public bool UndoLast { get; init; }
    public bool? RestorePoint { get; init; }
    public string? Preset { get; init; }
    public string? ProfilePath { get; init; }
    public string? Error { get; init; }

    public static bool IsCli(string[] args) => args.Length > 0;

    public static CliArgs Parse(string[] args)
    {
        bool help = false, list = false, apply = false, silent = false, undoLast = false;
        bool? restore = null;
        string? preset = null, profile = null, error = null;

        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a.StartsWith("--")) a = "/" + a[2..];
            else if (a.StartsWith("-") && !a.StartsWith("/")) a = "/" + a[1..];

            string? Next() => i + 1 < args.Length && !IsSwitch(args[i + 1]) ? args[++i] : null;

            switch (a.ToLowerInvariant())
            {
                case "/?" or "/help" or "/h":
                    help = true; break;
                case "/list":
                    list = true; break;
                case "/apply":
                    apply = true; break;
                case "/silent":
                    silent = true; break;
                case "/undo":
                {
                    var v = Next();
                    if (!string.Equals(v, "last", StringComparison.OrdinalIgnoreCase))
                        error ??= "Expected /undo last.";
                    else undoLast = true;
                    break;
                }
                case "/preset":
                {
                    var v = Next();
                    if (v is null) { error ??= "Expected a preset name after /preset."; break; }
                    preset = NormalizePreset(v);
                    if (preset is null) error ??= "Unknown preset '" + v + "'. Use recommended, privacy or everything.";
                    break;
                }
                case "/profile":
                {
                    var v = Next();
                    if (v is null) error ??= "Expected a file path after /profile.";
                    else profile = v;
                    break;
                }
                case "/restorepoint":
                {
                    var v = Next();
                    if (v is null) { error ??= "Expected yes or no after /restorepoint."; break; }
                    if (v.Equals("yes", StringComparison.OrdinalIgnoreCase) || v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase))
                        restore = true;
                    else if (v.Equals("no", StringComparison.OrdinalIgnoreCase) || v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase))
                        restore = false;
                    else error ??= "Expected /restorepoint yes or /restorepoint no.";
                    break;
                }
                default:
                    error ??= "Unknown option '" + args[i] + "'. Use /? for help.";
                    break;
            }
        }

        if (error is null && !help && !list && !apply && !undoLast)
            error = "Nothing to do. Use /? for help.";
        if (error is null && apply && preset is null && profile is null)
            error = "/apply needs /preset or /profile.";
        if (error is null && apply && preset is not null && profile is not null)
            error = "Use /preset or /profile, not both.";
        if (error is null && (list && apply || list && undoLast || apply && undoLast))
            error = "Use only one of /list, /apply or /undo last.";

        return new CliArgs
        {
            Help = help || error is not null && args.Any(x => x is "/?" or "/help" or "-?" or "--help"),
            List = list,
            Apply = apply,
            Silent = silent,
            UndoLast = undoLast,
            RestorePoint = restore,
            Preset = preset,
            ProfilePath = profile,
            Error = error,
        };
    }

    static bool IsSwitch(string raw)
    {
        var a = raw;
        if (a.StartsWith("--")) a = "/" + a[2..];
        else if (a.StartsWith('-') && !a.StartsWith('/')) a = "/" + a[1..];
        return a.ToLowerInvariant() is "/?" or "/help" or "/h" or "/list" or "/apply" or "/silent" or "/undo" or "/preset" or "/profile" or "/restorepoint";
    }

    public static string? NormalizePreset(string value)
    {
        if (value.Equals("recommended", StringComparison.OrdinalIgnoreCase)) return "recommended";
        if (value.Equals("privacy", StringComparison.OrdinalIgnoreCase)) return "privacy";
        if (value.Equals("everything", StringComparison.OrdinalIgnoreCase)) return "everything";
        return null;
    }

    public static string HelpText() =>
        """
        WinBloatFree command line

        The program needs administrator rights, the same as the graphical app.
        History and undo files are saved in the same folder as the graphical app
        (usually C:\ProgramData\WinBloatFree\history).

        Usage:
          WinBloatFree.exe /preset recommended|privacy|everything /apply
          WinBloatFree.exe /profile <file.json> /apply
          WinBloatFree.exe /list
          WinBloatFree.exe /undo last
          WinBloatFree.exe /?

        Options:
          /preset <name>         Selection: recommended, privacy or everything.
          /profile <file.json>   Load a saved selection. Unknown or not-applicable
                                 tweaks are reported and skipped.
          /apply                 Apply the selection. Needs /preset or /profile.
          /silent                Do not wait for confirmation. Messages still print.
          /restorepoint yes|no   Create a System Restore point first. Default is no.
          /list                  Show the current status of every tweak.
          /undo last             Undo the most recent run that can still be undone.
          /?                     Show this help.

        Exit codes:
          0  Success
          1  A change failed, or an unexpected error
          2  Not running as administrator
          3  Invalid arguments
          4  The profile file is missing or invalid
          5  Nothing to undo
        """.Replace("\r\n", "\n");
}

/// <summary>Runs a parsed command line against the same engine and history as the GUI.</summary>
public static class CliRunner
{
    public static int Run(
        CliArgs args,
        TweakCatalog catalog,
        ISystemAccess sys,
        HistoryStore store,
        bool isAdmin,
        TextWriter output,
        string appVersion,
        Func<string, string?>? createRestorePoint = null)
    {
        if (args.Help && args.Error is null)
        {
            output.WriteLine(CliArgs.HelpText());
            return CliExit.Ok;
        }
        if (args.Error is not null)
        {
            output.WriteLine(args.Error);
            output.WriteLine();
            output.WriteLine(CliArgs.HelpText());
            return CliExit.BadArgs;
        }
        if (!isAdmin)
        {
            output.WriteLine("WinBloatFree needs administrator rights. Right-click the exe, or run the command from an elevated Command Prompt or PowerShell.");
            return CliExit.NotAdmin;
        }

        var engine = new Engine(sys);
        try
        {
            if (args.List) return List(catalog, engine, output);
            if (args.UndoLast) return UndoLast(catalog, engine, store, output);
            if (args.Apply) return Apply(args, catalog, engine, store, output, appVersion, createRestorePoint);
        }
        catch (Exception ex)
        {
            output.WriteLine("Unexpected error: " + ex.Message);
            return CliExit.Failed;
        }
        return CliExit.BadArgs;
    }

    static int List(TweakCatalog catalog, Engine engine, TextWriter output)
    {
        var results = engine.DetectAll(catalog.Tweaks, parallel: true);
        output.WriteLine("Id\tStatus\tName");
        foreach (var (tweak, det) in results)
        {
            if (det.Status == TweakStatus.NotApplicable && Requirements.HideWhenUnmet(tweak.Requires)) continue;
            var name = Loc.TweakField(tweak.Id, "name", tweak.Name);
            output.WriteLine($"{tweak.Id}\t{StatusWord(tweak, det.Status)}\t{name}");
        }
        return CliExit.Ok;
    }

    static string StatusWord(Tweak t, TweakStatus s)
    {
        bool app = t.Actions.Any(a => a.Type is ActionType.Appx or ActionType.OneDriveUninstall);
        if (s == TweakStatus.Off && !(t.Group is not null && t.Actions.Count == 0))
            return Loc.AppliedOrOff(t.Id, t.AppliedLabel);
        return Loc.Status(s, isLevel: t.Group is not null, isLeaveAsIs: t.Group is not null && t.Actions.Count == 0, isApp: app);
    }

    static int UndoLast(TweakCatalog catalog, Engine engine, HistoryStore store, TextWriter output)
    {
        var run = store.LoadAll().OrderByDescending(r => r.StartedAt).FirstOrDefault(r => r.CanUndo);
        if (run is null)
        {
            output.WriteLine("There is no run that can be undone.");
            return CliExit.NothingToUndo;
        }
        output.WriteLine("Undoing the run from " + run.StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "...");
        var rep = engine.Undo(run);
        store.Save(run);
        bool needsRestart = RunSummary.NeedsRestartAfterUndo(run.Entries, id => catalog.Find(id)?.Restart == true);
        output.WriteLine(RunSummary.AfterUndo(rep, needsRestart));
        foreach (var m in rep.Messages) output.WriteLine(m);
        return rep.Failed > 0 ? CliExit.Failed : CliExit.Ok;
    }

    static int Apply(CliArgs args, TweakCatalog catalog, Engine engine, HistoryStore store, TextWriter output, string appVersion, Func<string, string?>? createRestorePoint)
    {
        var detections = engine.DetectAll(catalog.Tweaks, parallel: true)
            .ToDictionary(x => x.Tweak.Id, x => x.Detection, StringComparer.Ordinal);

        bool Listed(string id) =>
            !detections.TryGetValue(id, out var d)
            || d.Status != TweakStatus.NotApplicable
            || !Requirements.HideWhenUnmet(catalog.Find(id)?.Requires);

        HashSet<string> ids;
        int? pauseWeeks = null;
        if (args.ProfilePath is not null)
        {
            if (!File.Exists(args.ProfilePath))
            {
                output.WriteLine("Profile not found: " + args.ProfilePath);
                return CliExit.BadProfile;
            }
            SelectionProfile profile;
            try { profile = SelectionProfile.LoadFile(args.ProfilePath); }
            catch (Exception ex)
            {
                output.WriteLine("Could not read the profile: " + ex.Message);
                return CliExit.BadProfile;
            }
            var resolved = profile.Resolve(catalog, Listed);
            foreach (var id in resolved.Unknown) output.WriteLine("Unknown tweak in profile, skipped: " + id);
            foreach (var id in resolved.NotApplicable) output.WriteLine("Not applicable on this PC, skipped: " + id);
            ids = resolved.SelectedIds.ToHashSet(StringComparer.Ordinal);
            pauseWeeks = resolved.PauseWeeks;
        }
        else
        {
            var preset = Enum.Parse<Preset>(args.Preset!, ignoreCase: true);
            ids = Presets.Select(catalog, preset, t => Listed(t.Id));
        }

        if (ids.Contains("updates.level.pause") && pauseWeeks is null)
        {
            var pause = catalog.Find("updates.level.pause");
            if (int.TryParse(pause?.Parameter?.Default, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d))
                pauseWeeks = d;
        }

        bool PauseNeedsRefresh(Tweak t)
        {
            if (t.Id != "updates.level.pause") return true;
            if (pauseWeeks is not int want) return false;
            if (!detections.TryGetValue(t.Id, out var det)) return true;
            var expiry = det.Actions.FirstOrDefault(a => a.Current.Contains("PauseUpdatesExpiryTime", StringComparison.OrdinalIgnoreCase))?.Current;
            var weeks = PauseLength.WeeksRemaining(expiry, DateTime.UtcNow);
            if (weeks is null) return false;
            return weeks.Value.ToString(CultureInfo.InvariantCulture) != want.ToString(CultureInfo.InvariantCulture);
        }

        TweakStatus StatusOf(Tweak t) => detections.TryGetValue(t.Id, out var d) ? d.Status : TweakStatus.Unknown;
        var pending = Review.Pending(catalog, ids, StatusOf, PauseNeedsRefresh).ToList();

        if (pending.Count == 0)
        {
            output.WriteLine("Nothing to apply. Everything in the selection is already done or not on this PC.");
            return CliExit.Ok;
        }

        output.WriteLine("Applying " + pending.Count + " change" + (pending.Count == 1 ? "" : "s") + "...");
        bool restoreCreated = false;
        string? restoreNote = null;
        if (args.RestorePoint == true)
        {
            if (createRestorePoint is null)
            {
                output.WriteLine("A restore point was requested, but this build cannot create one. Continuing without it.");
            }
            else
            {
                var err = createRestorePoint($"WinBloatFree {appVersion}, before {pending.Count} changes");
                if (err is null)
                {
                    restoreCreated = true;
                    output.WriteLine("Restore point created.");
                }
                else
                {
                    restoreNote = err;
                    output.WriteLine("Could not create a restore point: " + err + " Continuing without it.");
                }
            }
        }

        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        if (pauseWeeks is int weeks) parameters["updates.level.pause"] = weeks.ToString(CultureInfo.InvariantCulture);

        bool first = true;
        var run = engine.Apply(pending, parameters.Count == 0 ? null : parameters, appVersion, checkpoint: r =>
        {
            if (first)
            {
                store.EnsureUniqueId(r);
                r.RestorePointCreated = restoreCreated;
                r.RestorePointNote = restoreNote;
                first = false;
            }
            store.Save(r);
        });
        store.Save(run);
        bool needsRestart = run.Entries.Any(e => e.Result == EntryResult.Changed && catalog.Find(e.TweakId)?.Restart == true);
        output.WriteLine(RunSummary.AfterApply(run, needsRestart, RunSummary.AppRemovalPendingRestart(run)));
        foreach (var e in run.Entries.Where(e => e.Result == EntryResult.Failed))
            output.WriteLine(e.TweakName + ": " + (e.Message ?? "failed"));
        return run.FailedCount > 0 ? CliExit.Failed : CliExit.Ok;
    }
}

