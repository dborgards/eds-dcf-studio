using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One rule the project configuration turns off or changes for the file in front: the rule code and the setting.</summary>
public sealed partial class RuleChangeViewModel : ObservableObject
{
    /// <summary>Creates the row of <paramref name="change"/>.</summary>
    /// <param name="change">The change.</param>
    /// <param name="localizer">Renders the setting.</param>
    public RuleChangeViewModel(RuleChange change, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(localizer);

        Change = change;
        SettingText = string.Empty;
        DisplayTitle = string.Empty;
        Relocalize(localizer);
    }

    /// <summary>The change the row shows.</summary>
    public RuleChange Change { get; }

    /// <summary>The rule code (<c>VAL005</c>); a protocol term, never translated.</summary>
    public string Code => Change.Code;

    /// <summary>The title of the rule from EdsDcfNet's catalogue (English); empty when the catalogue does not know it.</summary>
    public string RuleTitle => RuleCatalog.Find(Change.Code)?.Title ?? string.Empty;

    /// <summary>The studio's plain title of the rule in the current UI language; the catalogue's title when the studio has none.</summary>
    [ObservableProperty]
    public partial string DisplayTitle { get; private set; }

    /// <summary><see langword="true"/> when the rule is turned off.</summary>
    public bool IsOff => Change.IsOff;

    /// <summary>"off", "error" or "warning", in the current UI language.</summary>
    [ObservableProperty]
    public partial string SettingText { get; private set; }

    internal void Relocalize(ILocalizer localizer)
    {
        SettingText = localizer[Change.Severity switch
        {
            null => "Rules_SettingOff",
            EdsDcfNet.Validation.IniValidationSeverity.Error => "Rules_SettingError",
            _ => "Rules_SettingWarning",
        }];

        // The titles of the rules about two files name their formats; a project configuration applies to INI files.
        DisplayTitle = localizer.FindRuleText(Change.Code) is { } text
            ? string.Format(CultureInfo.InvariantCulture, text.Title, "DCF", "EDS")
            : RuleTitle;
    }
}

/// <summary>
/// What the problems panel says about the project configuration of the document in front: the
/// chip, the flyout and the notice. The texts are recipes, so that a language change renders them
/// again; the file name, the path, the rule codes and the library's message are never translated.
/// </summary>
public sealed partial class ProjectRulesViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private Func<ILocalizer, string> _summary = _ => string.Empty;
    private Func<ILocalizer, string> _notice = _ => string.Empty;

    /// <summary>Creates the state for a document without a project configuration.</summary>
    /// <param name="localizer">Renders the texts.</param>
    public ProjectRulesViewModel(ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);

        _localizer = localizer;
        FileName = string.Empty;
        Path = string.Empty;
        ChipTooltip = string.Empty;
        Summary = string.Empty;
        Notice = string.Empty;
        Changes = [];
    }

    /// <summary><see langword="true"/> when a configuration file was found for the document, usable or not.</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; private set; }

    /// <summary><see langword="true"/> when the configuration could not be used or excludes the file: the chip is drawn as a warning.</summary>
    [ObservableProperty]
    public partial bool IsWarning { get; private set; }

    /// <summary>The name of the configuration file, as the chip shows it. Not translated.</summary>
    [ObservableProperty]
    public partial string FileName { get; private set; }

    /// <summary>The full path of the configuration file. Not translated.</summary>
    [ObservableProperty]
    public partial string Path { get; private set; }

    /// <summary>The tooltip of the chip: the full path, after a translated lead-in.</summary>
    [ObservableProperty]
    public partial string ChipTooltip { get; private set; }

    /// <summary>What the configuration does for this file, in a sentence, for the top of the flyout.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; }

    /// <summary>The rules the configuration turns off or changes for this file; rule codes in their own words.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    public partial IReadOnlyList<RuleChangeViewModel> Changes { get; private set; }

    /// <summary><see langword="true"/> when <see cref="Changes"/> is not empty.</summary>
    public bool HasChanges => Changes.Count > 0;

    /// <summary>
    /// A sentence that must not be missed: the configuration was found and could not be used, or it
    /// excludes the file. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; }

    /// <summary><see langword="true"/> when <see cref="Notice"/> says something.</summary>
    public bool HasNotice => Notice.Length > 0;

    /// <summary>Shows what <paramref name="rules"/> means for the document in front.</summary>
    /// <param name="rules">The configuration that was found, or none.</param>
    public void Update(ProjectRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        IsVisible = rules.Found;
        FileName = rules.ConfigurationFileName ?? string.Empty;
        Path = rules.ConfigurationPath ?? string.Empty;
        IsWarning = rules.Status == ProjectRulesStatus.Invalid || rules.IsExcluded;
        Changes = [.. rules.Changes.Select(c => new RuleChangeViewModel(c, _localizer))];

        string path = Path;
        string error = rules.Error ?? string.Empty;
        int changed = rules.Changes.Count;
        bool excluded = rules.IsExcluded;
        switch (rules.Status)
        {
            case ProjectRulesStatus.None:
                _summary = _ => string.Empty;
                _notice = _ => string.Empty;
                break;
            case ProjectRulesStatus.Invalid:
                _summary = l => l["Rules_SummaryInvalid"];
                _notice = l => l.Format("Rules_NoticeInvalid", path, error);
                break;
            default:
                _summary = changed == 0 ? l => l["Rules_SummaryNone"] : l => l.Format("Rules_SummaryChanged", changed);
                _notice = excluded ? l => l.Format("Rules_NoticeExcluded", path) : _ => string.Empty;
                break;
        }

        Render();
    }

    internal void Relocalize()
    {
        foreach (RuleChangeViewModel change in Changes)
        {
            change.Relocalize(_localizer);
        }

        Render();
    }

    private void Render()
    {
        ChipTooltip = Path.Length == 0 ? string.Empty : _localizer.Format("Rules_ChipTooltip", Path);
        Summary = _summary(_localizer);
        Notice = _notice(_localizer);
    }
}
