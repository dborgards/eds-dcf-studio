using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Core.Vendors;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>The About panel: which build is running, on what, and where the project lives.</summary>
public sealed partial class AboutViewModel : ObservableObject
{
    private readonly AppInfo _info;
    private readonly ILocalizer _localizer;
    private readonly CrashReportFile? _crashReportFile;
    private readonly IManualService? _manual;
    private readonly IReleasePageService? _releases;

    /// <summary>Describes the running build and reads the report of the last crash, if there is one.</summary>
    /// <param name="info">The running build.</param>
    /// <param name="localizer">The UI language.</param>
    /// <param name="crashReportFile">Where a crash leaves its report; <see langword="null"/> for nowhere.</param>
    /// <param name="manual">Opens the user manual; <see langword="null"/> when there is no way to.</param>
    /// <param name="releases">Shows the latest release; <see langword="null"/> when a store updates the application.</param>
    public AboutViewModel(AppInfo info, ILocalizer localizer, CrashReportFile? crashReportFile = null, IManualService? manual = null, IReleasePageService? releases = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(localizer);

        _info = info;
        _localizer = localizer;
        _crashReportFile = crashReportFile;
        _manual = manual;
        _releases = releases;
        CrashReport = crashReportFile?.Read();
        Commit = CommitText();
        VendorList = VendorListText();
        _localizer.LanguageChanged += (_, _) =>
        {
            Commit = CommitText();
            VendorList = VendorListText();
            OnPropertyChanged(nameof(CrashNote));
        };
    }

    public string Version => _info.Version;

    /// <summary>The short commit hash, or "unknown" in the current UI language.</summary>
    [ObservableProperty]
    public partial string Commit { get; set; }

    public string Runtime => _info.Runtime;

    public string Platform => $"{_info.OperatingSystem} ({_info.Architecture})";

    public string EdsDcfNetVersion => _info.EdsDcfNetVersion;

    public string? UiFrameworkVersion => _info.UiFrameworkVersion;

    /// <summary>Everything above as plain English text, for the clipboard and a bug report.</summary>
    public string Report => _info.ToReport();

    /// <summary>The report an earlier run left when it ended unexpectedly; <see langword="null"/> when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCrashReport), nameof(CrashNote))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCrashReportCommand))]
    public partial CrashReport? CrashReport { get; private set; }

    /// <summary><see langword="true"/> while there is a crash report to look at.</summary>
    public bool HasCrashReport => CrashReport is not null;

    /// <summary>When the application ended unexpectedly and what the user can do with the report; empty without one.</summary>
    public string CrashNote => CrashReport is { } report
        ? _localizer.Format("About_CrashNote", report.WrittenAt.ToString("g", _localizer.Culture))
        : string.Empty;

    /// <summary>Deletes the crash report from the user's computer.</summary>
    [RelayCommand(CanExecute = nameof(HasCrashReport))]
    private void DeleteCrashReport()
    {
        if (_crashReportFile?.TryDelete() == true)
        {
            CrashReport = null;
        }
    }

    /// <summary>Raised when the system could not open the manual.</summary>
    public event EventHandler? ManualNotOpened;

    /// <summary>Opens the user manual: the German one in German, the English one in every other language.</summary>
    [RelayCommand]
    private async Task OpenManualAsync()
    {
        if (_manual is null || !await _manual.OpenAsync(_localizer.Culture.TwoLetterISOLanguageName))
        {
            ManualNotOpened?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary><see langword="true"/> when the user has to look for new versions; a store does it by itself.</summary>
    public bool OffersReleases => _releases is not null;

    /// <summary>Raised when the system could not open the page of the latest release.</summary>
    public event EventHandler? ReleasesNotOpened;

    /// <summary>Opens the page of the latest release in the browser. The application makes no connection itself.</summary>
    [RelayCommand(CanExecute = nameof(OffersReleases))]
    private async Task OpenReleasesAsync()
    {
        if (!await _releases!.OpenAsync())
        {
            ReleasesNotOpened?.Invoke(this, EventArgs.Empty);
        }
    }

    public Uri RepositoryUrl => ProjectLinks.Repository;

    public Uri IssuesUrl => ProjectLinks.Issues;

    public Uri SponsorUrl => ProjectLinks.Sponsor;

    /// <summary>Where the vendor names come from and how old the copy is.</summary>
    [ObservableProperty]
    public partial string VendorList { get; set; }

    private string VendorListText()
        => _localizer.Format("About_VendorList", VendorDirectory.Bundled.AsOf?.ToString("d", _localizer.Culture) ?? _localizer["About_Unknown"]);

    private string CommitText() => _info.ShortCommit ?? _localizer["About_Unknown"];
}
