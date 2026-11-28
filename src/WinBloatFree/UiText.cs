using WinBloatFree.Core;

namespace WinBloatFree;

/// <summary>Bound UI strings. Call Refresh after the language changes.</summary>
public sealed class UiText : Observable
{
    public string NavCategories => Loc.Get("nav.categories");
    public string NavRestore => Loc.Get("nav.restore");
    public string NavHistory => Loc.Get("nav.history");
    public string NavTagline => Loc.Get("nav.tagline");
    public string BtnAbout => Loc.Get("btn.about");
    public string BtnSource => Loc.Get("btn.source");
    public string AboutDonate => Loc.Get("about.donate");
    public string BtnIssue => Loc.Get("btn.issue");
    public string LabelPreset => Loc.Get("label.preset");
    public string PresetRecommended => Loc.Get("preset.recommended");
    public string PresetRecommendedTip => Loc.Get("preset.recommended.tip");
    public string PresetPrivacy => Loc.Get("preset.privacy");
    public string PresetPrivacyTip => Loc.Get("preset.privacy.tip");
    public string PresetEverything => Loc.Get("preset.everything");
    public string PresetEverythingTip => Loc.Get("preset.everything.tip");
    public string PresetCustom => Loc.Get("preset.custom");
    public string PresetCustomTip => Loc.Get("preset.custom.tip");
    public string SearchPlaceholder => Loc.Get("search.placeholder");
    public string BtnSelectAll => Loc.Get("btn.selectAll");
    public string BtnClear => Loc.Get("btn.clear");
    public string BtnSaveSelection => Loc.Get("btn.saveSelection");
    public string BtnLoadSelection => Loc.Get("btn.loadSelection");
    public string BtnOpenHistoryFolder => Loc.Get("btn.openHistoryFolder");
    public string ColTweak => Loc.Get("col.tweak");
    public string ColRisk => Loc.Get("col.risk");
    public string ColStatus => Loc.Get("col.status");
    public string SearchEmpty => Loc.Get("search.empty");
    public string NavOptions => Loc.Get("nav.options");
    public string HistoryEmpty => Loc.Get("history.empty");
    public string BtnUndoThisRun => Loc.Get("btn.undoThisRun");
    public string LabelDetails => Loc.Get("label.details");
    public string BtnGetFromStore => Loc.Get("btn.getFromStore");
    public string HistorySavedIn => Loc.Get("history.savedIn");
    public string DetailWhatItDoes => Loc.Get("detail.whatItDoes");
    public string DetailWhatChanges => Loc.Get("detail.whatChanges");
    public string DetailGoodToKnow => Loc.Get("detail.goodToKnow");
    public string DetailHowUndoWorks => Loc.Get("detail.howUndoWorks");
    public string BtnViewJson => Loc.Get("btn.viewJson");
    public string BtnClearSelection => Loc.Get("btn.clearSelection");
    public string BtnReviewChanges => Loc.Get("btn.reviewChanges");
    public string ReviewIntro => Loc.Get("review.intro");
    public string LabelRestart => Loc.Get("label.restart");
    public string BtnBack => Loc.Get("btn.back");
    public string ResultCouldNotApply => Loc.Get("result.couldNotApply");
    public string ResultAlreadyDone => Loc.Get("result.alreadyDone");
    public string ResultTechnicalDetails => Loc.Get("result.technicalDetails");
    public string ResultReinstallFromStore => Loc.Get("result.reinstallFromStore");
    public string BtnClose => Loc.Get("btn.close");
    public string BtnRestartLater => Loc.Get("btn.restartLater");
    public string BtnRestartNow => Loc.Get("btn.restartNow");
    public string JsonTitle => Loc.Get("json.title");
    public string JsonIntro => Loc.Get("json.intro");
    public string BtnCancel => Loc.Get("btn.cancel");
    public string TipTheme => Loc.Get("tip.theme");
    public string TipMinimize => Loc.Get("tip.minimize");
    public string TipMaximize => Loc.Get("tip.maximize");
    public string TipClose => Loc.Get("tip.close");
    public string TipLanguage => Loc.Get("tip.language");

    public void Refresh() => RaiseAll();
}

public sealed class LanguageOption : Observable
{
    public LanguageOption(string value, string key)
    {
        Value = value;
        Key = key;
    }

    public string Value { get; }
    public string Key { get; }
    public string Label => Loc.Get(Key);
    public void Refresh() => Raise(nameof(Label));
}
