using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Files;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// What the problems panel says about the EDS a DCF, or the XDD an XDC, is checked against: the chip and its flyout. The
/// texts are recipes, so that a language change renders them again; the file name, the path and the
/// library's message are never translated.
/// </summary>
public sealed partial class DataSheetViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private Func<ILocalizer, string> _summary = _ => string.Empty;
    private bool _isXml;

    /// <summary>Creates the state for a document that has no EDS to look for.</summary>
    /// <param name="localizer">Renders the texts.</param>
    public DataSheetViewModel(ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);

        _localizer = localizer;
        ChipText = string.Empty;
        Path = string.Empty;
        Summary = string.Empty;
        Scope = string.Empty;
    }

    /// <summary><see langword="true"/> for a DCF or XDC with a file: also when it is not checked, so that "no issues" is not read as "fits its EDS".</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; private set; }

    /// <summary><see langword="true"/> when the document was checked against the EDS.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; private set; }

    /// <summary><see langword="true"/> when the EDS was found and could not be read: the chip is drawn as a warning.</summary>
    [ObservableProperty]
    public partial bool IsWarning { get; private set; }

    /// <summary><see langword="true"/> when there was no check, for a reason that is no fault: the chip is drawn muted.</summary>
    [ObservableProperty]
    public partial bool IsMuted { get; private set; }

    /// <summary>The file name of the EDS, or its format when none is known. Not translated.</summary>
    [ObservableProperty]
    public partial string ChipText { get; private set; }

    /// <summary>The full path of the EDS; empty when it was not found. Not translated.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPath))]
    public partial string Path { get; private set; }

    /// <summary><see langword="true"/> when <see cref="Path"/> says something.</summary>
    public bool HasPath => Path.Length > 0;

    /// <summary>What the document was checked against, or why it was not, in a sentence.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; }

    /// <summary>Where the file is looked for, and how long a chosen one counts.</summary>
    [ObservableProperty]
    public partial string Scope { get; private set; }

    /// <summary><see langword="true"/> when the user chose the EDS, which can be taken back.</summary>
    [ObservableProperty]
    public partial bool IsChosen { get; private set; }

    /// <summary><see langword="true"/> when the EDS may be missing only because a sandbox hides the folder.</summary>
    [ObservableProperty]
    public partial bool OffersFolder { get; private set; }

    /// <summary>The format the file has to have: XDD for an XDC, else EDS.</summary>
    public DeviceDescriptionFormat Format => _isXml ? DeviceDescriptionFormat.Xdd : DeviceDescriptionFormat.Eds;

    /// <summary>Shows what came of looking for the EDS.</summary>
    /// <param name="reference">The EDS, or why there is none.</param>
    public void Update(DataSheetReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);

        _isXml = reference.IsXml;
        (string configuration, string sheet) = (reference.ConfigurationName, reference.DataSheetName);
        IsVisible = reference.Status != DataSheetStatus.NotApplicable;
        IsChecked = reference.Status == DataSheetStatus.Applied;
        IsWarning = reference.Status is DataSheetStatus.Unreadable or DataSheetStatus.NotCheckable;
        IsMuted = !IsChecked && !IsWarning;
        IsChosen = reference.IsChosen;
        OffersFolder = FileGrants.Current is not null && !IsChosen && reference.Status is DataSheetStatus.NotFound or DataSheetStatus.Unreadable;
        ChipText = reference.FileName.Length > 0 ? reference.FileName : sheet;
        Path = reference.Path ?? string.Empty;

        string name = reference.FileName;
        string error = reference.Error ?? string.Empty;
        _summary = reference.Status switch
        {
            DataSheetStatus.Applied => l => l.Format("DataSheet_Checked", name, configuration),
            DataSheetStatus.SwitchedOff => l => l.Format("DataSheet_SwitchedOff", sheet),
            DataSheetStatus.NotNamed => l => l["DataSheet_NotNamed"],
            DataSheetStatus.NotFound when reference.IsChosen => l => l.Format("DataSheet_ChosenGone", name, sheet),
            DataSheetStatus.NotFound => l => l.Format("DataSheet_NotFound", name, configuration, sheet),
            DataSheetStatus.Unreadable => l => l.Format("DataSheet_Unreadable", name, error, sheet),
            DataSheetStatus.NotCheckable => l => l.Format("DataSheet_NotCheckable", name, configuration),
            _ => _ => string.Empty,
        };
        Relocalize();
    }

    internal void Relocalize()
    {
        Summary = _summary(_localizer);
        Scope = _localizer[_isXml ? "DataSheet_ScopeXml" : "DataSheet_Scope"];
    }
}
