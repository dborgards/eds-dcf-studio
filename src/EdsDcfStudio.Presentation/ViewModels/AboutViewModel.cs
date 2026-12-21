using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Core.Vendors;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>The About panel: which build is running, on what, and where the project lives.</summary>
public sealed partial class AboutViewModel : ObservableObject
{
    private readonly AppInfo _info;
    private readonly ILocalizer _localizer;

    public AboutViewModel(AppInfo info, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(localizer);

        _info = info;
        _localizer = localizer;
        Commit = CommitText();
        VendorList = VendorListText();
        _localizer.LanguageChanged += (_, _) =>
        {
            Commit = CommitText();
            VendorList = VendorListText();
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
