using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinBloatFree.Core;

/// <summary>
/// A saved checkbox selection: tweak ids, the Windows Update level, and optional pause length.
/// Unknown or not-applicable ids are reported and skipped; the rest still load.
/// </summary>
public sealed class SelectionProfile
{
    public int Version { get; set; } = 1;

    /// <summary>Checked tweak ids, not including the exclusive Windows Update level.</summary>
    public List<string> Tweaks { get; set; } = new();

    /// <summary>The selected Windows Update level, for example updates.level.pause.</summary>
    public string? UpdateLevel { get; set; }

    /// <summary>Pause length in weeks, used when UpdateLevel is updates.level.pause.</summary>
    public int? PauseWeeks { get; set; }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static SelectionProfile FromSelection(TweakCatalog catalog, IEnumerable<string> selectedIds, int? pauseWeeks = null)
    {
        var selected = new HashSet<string>(selectedIds, StringComparer.Ordinal);
        string? level = catalog.Tweaks.FirstOrDefault(t => t.Group == "wu-level" && selected.Contains(t.Id))?.Id;
        var tweaks = catalog.Tweaks
            .Where(t => selected.Contains(t.Id) && t.Group != "wu-level")
            .Select(t => t.Id)
            .ToList();
        return new SelectionProfile
        {
            Version = 1,
            Tweaks = tweaks,
            UpdateLevel = level,
            PauseWeeks = level == "updates.level.pause" ? pauseWeeks : null,
        };
    }

    public static SelectionProfile Parse(string json)
    {
        var p = JsonSerializer.Deserialize<SelectionProfile>(json, JsonOptions)
            ?? throw new InvalidDataException("The profile file is empty.");
        if (p.Version < 1) p.Version = 1;
        p.Tweaks ??= new();
        return p;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static SelectionProfile LoadFile(string path) => Parse(File.ReadAllText(path));

    public void SaveFile(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, ToJson());
    }

    /// <summary>Resolves this profile against a catalog. Unknown and not-applicable ids are listed, not treated as errors.</summary>
    public ProfileResolution Resolve(TweakCatalog catalog, Func<string, bool>? isApplicable = null)
    {
        var applicable = isApplicable ?? (_ => true);
        var unknown = new List<string>();
        var notApplicable = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        void consider(string? id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            if (catalog.Find(id) is null) { if (!unknown.Contains(id)) unknown.Add(id); return; }
            if (!applicable(id)) { if (!notApplicable.Contains(id)) notApplicable.Add(id); return; }
            ids.Add(id);
        }

        foreach (var id in Tweaks) consider(id);
        consider(UpdateLevel);

        // Exclusive group: keep only the chosen update level, or leave-as-is if none resolved.
        var levels = catalog.Tweaks.Where(t => t.Group == "wu-level").ToList();
        var chosen = levels.FirstOrDefault(t => ids.Contains(t.Id));
        foreach (var t in levels) ids.Remove(t.Id);
        if (chosen is not null) ids.Add(chosen.Id);
        else
        {
            var leave = levels.FirstOrDefault(t => t.Actions.Count == 0);
            if (leave is not null) ids.Add(leave.Id);
        }

        int? weeks = null;
        if (chosen?.Id == "updates.level.pause")
        {
            var opts = chosen.Parameter?.Options.Select(o => o.Value).ToHashSet() ?? new HashSet<string>();
            if (PauseWeeks is int w && opts.Contains(w.ToString())) weeks = w;
            else if (int.TryParse(chosen.Parameter?.Default, out var d)) weeks = d;
        }

        return new ProfileResolution(ids, unknown, notApplicable, weeks);
    }
}

public sealed record ProfileResolution(
    IReadOnlySet<string> SelectedIds,
    IReadOnlyList<string> Unknown,
    IReadOnlyList<string> NotApplicable,
    int? PauseWeeks);
