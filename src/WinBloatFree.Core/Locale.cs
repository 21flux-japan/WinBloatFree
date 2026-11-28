using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace WinBloatFree.Core;

/// <summary>
/// UI and catalog strings for English and Japanese. English is the built-in catalog
/// wording. Japanese overlays are embedded in the assembly, not satellite files.
/// </summary>
public static class Loc
{
    public const string English = "en";
    public const string Japanese = "ja";
    public const string System = "system";

    static readonly Dictionary<string, Dictionary<string, string>> Ui = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, Dictionary<string, string>> CatalogJa = new(StringComparer.Ordinal);
    static bool _loaded;
    static string _preference = System;
    static string _resolved = English;

    public static string Preference => _preference;
    public static string Language => _resolved;
    public static bool IsJapanese => _resolved == Japanese;

    public static event Action? Changed;

    public static void Initialize(string? preference, string? windowsUiLanguage = null)
    {
        EnsureLoaded();
        _preference = string.IsNullOrWhiteSpace(preference) ? System : preference.Trim().ToLowerInvariant();
        if (_preference is not (System or English or Japanese)) _preference = System;
        _resolved = Resolve(_preference, windowsUiLanguage);
        Changed?.Invoke();
    }

    public static void SetPreference(string preference, string? windowsUiLanguage = null) =>
        Initialize(preference, windowsUiLanguage);

    public static string Resolve(string preference, string? windowsUiLanguage = null)
    {
        if (string.Equals(preference, Japanese, StringComparison.OrdinalIgnoreCase)) return Japanese;
        if (string.Equals(preference, English, StringComparison.OrdinalIgnoreCase)) return English;
        var ui = windowsUiLanguage;
        if (string.IsNullOrEmpty(ui))
        {
            try { ui = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName; }
            catch (CultureNotFoundException) { ui = English; }
        }
        return string.Equals(ui, Japanese, StringComparison.OrdinalIgnoreCase) || (ui?.StartsWith("ja", StringComparison.OrdinalIgnoreCase) == true)
            ? Japanese : English;
    }

    public static string Get(string key, params object[]? args)
    {
        EnsureLoaded();
        var text = Lookup(Ui, _resolved, key) ?? Lookup(Ui, English, key) ?? key;
        if (args is { Length: > 0 })
        {
            try { return string.Format(CultureInfo.InvariantCulture, text, args); }
            catch (FormatException) { return text; }
        }
        return text;
    }

    public static string TweakField(string tweakId, string field, string fallback)
    {
        EnsureLoaded();
        if (IsJapanese && CatalogJa.TryGetValue(tweakId, out var map) && map.TryGetValue(field, out var s) && !string.IsNullOrEmpty(s))
            return s;
        return fallback;
    }

    public static string CategoryField(string categoryId, string field, string fallback) =>
        TweakField("category:" + categoryId, field, fallback);

    public static string OptionLabel(string tweakId, string value, string fallback)
    {
        EnsureLoaded();
        if (IsJapanese && CatalogJa.TryGetValue(tweakId, out var map) && map.TryGetValue("option:" + value, out var s) && !string.IsNullOrEmpty(s))
            return s;
        return fallback;
    }

    public static string Status(TweakStatus status, bool isLevel = false, bool isLeaveAsIs = false, bool isApp = false) =>
        status switch
        {
            TweakStatus.Unknown => Get("status.checking"),
            TweakStatus.On when isLevel => Get("status.notSet"),
            TweakStatus.On => Get("status.currentlyOn"),
            TweakStatus.Partial when isLevel => Get("status.partlySet"),
            TweakStatus.Partial => Get("status.partlyOn"),
            TweakStatus.Off when isLeaveAsIs => "",
            TweakStatus.Off => Get("status.alreadyOff"),
            TweakStatus.NotPresent => isApp ? Get("status.notInstalled") : Get("status.notOnThisPc"),
            TweakStatus.NotApplicable => Get("status.notApplicable"),
            TweakStatus.CheckFailed => Get("status.couldNotCheck"),
            _ => "",
        };

    public static string AppliedOrOff(string tweakId, string? appliedLabel)
    {
        if (!string.IsNullOrEmpty(appliedLabel))
            return IsJapanese ? TweakField(tweakId, "appliedLabel", appliedLabel) : appliedLabel;
        return Get("status.alreadyOff");
    }

    public static string RiskText(Risk risk) => risk switch
    {
        Risk.Safe => Get("risk.safe"),
        Risk.Moderate => Get("risk.moderate"),
        Risk.Advanced => Get("risk.advanced"),
        _ => risk.ToString(),
    };

    public static string StartType(ServiceStart? s) => s switch
    {
        ServiceStart.AutomaticDelayed => Get("start.automaticDelayed"),
        ServiceStart.Automatic => Get("start.automatic"),
        ServiceStart.Manual => Get("start.manual"),
        ServiceStart.Disabled => Get("start.disabled"),
        ServiceStart.Boot => Get("start.boot"),
        ServiceStart.System => Get("start.system"),
        null => Get("start.unknown"),
        _ => s.Value.ToString(),
    };

    public static string ActionStatus(ActionState s)
    {
        if (s.Failed) return Get("status.couldNotCheck");
        if (!s.Present) return Get("status.notOnThisPc");
        return s.Applied ? Get("status.done") : Get("status.stillOn");
    }

    public static string UndoText(Tweak t)
    {
        var overlay = TweakField(t.Id, "undo", "");
        if (IsJapanese && !string.IsNullOrEmpty(overlay)) return overlay;
        if (!string.IsNullOrEmpty(t.Undo) && !IsJapanese) return t.Undo!;
        if (t.Actions.Count == 0) return Get("undo.nothing");
        var types = t.Actions.Select(a => a.Type).Distinct().ToList();
        if (types.Contains(ActionType.Appx)) return Get("undo.appx");
        var parts = new List<string>();
        if (types.Any(x => x is ActionType.Registry or ActionType.RegistryDelete or ActionType.RegistryToken))
            parts.Add(Get("undo.registry"));
        if (types.Contains(ActionType.Service)) parts.Add(Get("undo.service"));
        if (types.Contains(ActionType.Task)) parts.Add(Get("undo.task"));
        if (types.Contains(ActionType.NvidiaDrs)) parts.Add(Get("undo.nvidia"));
        if (parts.Count == 0) return Review.UndoText(t);
        var list = parts.Count == 1 ? parts[0] : string.Join("、", parts.Take(parts.Count - 1)) + (IsJapanese ? "と" : " and ") + parts[^1];
        if (!IsJapanese && parts.Count > 1)
            list = string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
        return Get(types.Contains(ActionType.Service) ? "undo.generated.services" : "undo.generated", list);
    }

    static string? Lookup(Dictionary<string, Dictionary<string, string>> bag, string lang, string key) =>
        bag.TryGetValue(lang, out var map) && map.TryGetValue(key, out var s) ? s : null;

    static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        LoadUi(English, "WinBloatFree.Locale.ui-en.json");
        LoadUi(Japanese, "WinBloatFree.Locale.ui-ja.json");
        LoadCatalogJa("WinBloatFree.Locale.catalog-ja.json");
    }

    static void LoadUi(string lang, string resource)
    {
        var json = ReadResource(resource);
        if (json is null) return;
        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip });
        if (map is not null) Ui[lang] = new Dictionary<string, string>(map, StringComparer.Ordinal);
    }

    static void LoadCatalogJa(string resource)
    {
        var json = ReadResource(resource);
        if (json is null) return;
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("categories", out var cats))
        {
            foreach (var c in cats.EnumerateObject())
                CatalogJa["category:" + c.Name] = Flat(c.Value);
        }
        if (root.TryGetProperty("tweaks", out var tweaks))
        {
            foreach (var t in tweaks.EnumerateObject())
                CatalogJa[t.Name] = Flat(t.Value);
        }
    }

    static Dictionary<string, string> Flat(JsonElement el)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (el.ValueKind != JsonValueKind.Object) return map;
        foreach (var p in el.EnumerateObject())
        {
            if (p.Name == "options" && p.Value.ValueKind == JsonValueKind.Object)
            {
                foreach (var o in p.Value.EnumerateObject())
                    map["option:" + o.Name] = o.Value.GetString() ?? "";
            }
            else if (p.Value.ValueKind == JsonValueKind.String)
                map[p.Name] = p.Value.GetString() ?? "";
        }
        return map;
    }

    static string? ReadResource(string name)
    {
        var asm = typeof(Loc).Assembly;
        using var s = asm.GetManifestResourceStream(name);
        if (s is null) return null;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }
}
