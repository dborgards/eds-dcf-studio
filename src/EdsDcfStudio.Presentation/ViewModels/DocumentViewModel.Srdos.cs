using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>The SRDOs, in a view of their own.</content>
public sealed partial class DocumentViewModel
{
    /// <summary>
    /// <see langword="true"/> while the SRDOs are shown, in the place the source, the PDOs, the profile
    /// objects and the formulas would take: only one of them shows. Per document, and not kept between sessions.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOverview))]
    [NotifyPropertyChangedFor(nameof(SrdosReplaceOverview))]
    [NotifyPropertyChangedFor(nameof(PaneBesideTable))]
    [NotifyPropertyChangedFor(nameof(OffersSrdos))]
    public partial bool ShowSrdos { get; set; }

    /// <summary>The SRDOs of the file; <see langword="null"/> until they were shown for the first time.</summary>
    [ObservableProperty]
    public partial SrdoMapViewModel? Srdos { get; private set; }

    /// <summary><see langword="true"/> while the SRDOs stand where the file overview was, beside the tree.</summary>
    public bool SrdosReplaceOverview => !IsTableView && ShowSrdos;

    /// <summary>Whether the file has SRDOs. Most devices have none, and are not offered the view.</summary>
    public bool HasSrdos => SrdoReader.HasAny(Document);

    /// <summary>Whether the button of the view is there: also while the view shows that the last SRDO is gone.</summary>
    public bool OffersSrdos => HasSrdos || ShowSrdos;

    partial void OnShowSrdosChanged(bool value)
    {
        if (!value)
        {
            return;
        }

        ShowSource = false;
        ShowPdos = false;
        ShowProfile = false;
        ShowNodeIds = false;
        Srdos ??= new SrdoMapViewModel(this, _localizer);
        Srdos.Select(SelectedEntry?.Index, SelectedEntry?.SubIndex);
    }

    private void ReloadSrdos()
    {
        OnPropertyChanged(nameof(HasSrdos));
        OnPropertyChanged(nameof(OffersSrdos));
        Srdos?.Reload();
    }
}
