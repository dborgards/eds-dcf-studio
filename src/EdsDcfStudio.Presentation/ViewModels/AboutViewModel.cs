using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Core.Vendors;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>The About panel: which build is running, on what, and where the project lives.</summary>
public sealed partial class AboutViewModel : ObservableObject
{
    private readonly AppInfo _info;
    private readonly ILocalizer _localizer;
    private readonly CrashReportFile? _crashReportFile;

    /// <summary>Describes the running build and reads the report of the last crash, if there is one.</summary>
    /// <param name="info">The running build.</param>
    /// <param name="localizer">The UI language.</param>
    /// <param name="crashReportFile">Where a crash leaves its report; <see langword="null"/> for nowhere.</param>
    public AboutViewModel(AppInfo info, ILocalizer localizer, CrashReportFile? crashReportFile = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(localizer);

        _info = info;
        _localizer = localizer;
        _crashReportFile = crashReportFile;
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
