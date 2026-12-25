using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>The SRDOs, in a view of their own.</content>
public sealed partial class DocumentViewModel
{
    // Whether the objects were last shown as those of a device with SRDOs.
    private bool _offeredSafety;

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

    void IPdoHost.StoreSignature(int number)
    {
        if (!History.IsEditable || !CommitBeforeOpeningAField()
            || SrdoReader.Read(Document).FirstOrDefault(s => s.Number == number) is not { } srdo
            || SrdoSignature.Store(Document, srdo) is not { } change)
        {
            return;
        }

        string title = SrdoViewModel.TitleOf(number);
        History.Execute(new EditCommand(l => l.Format("Edit_StoreSignature", title), change.Apply, change.Revert, _byAddress[(SrdoSignature.Index, (byte)number)])
        {
            Report = kind => SignatureReport([change], kind),
        });
    }

    // A signature that was right stays right: whoever changes a parameter here has changed it on purpose.
    // One that was wrong is left alone (docs/decisions/0041-editing-srdos.md).
    private Func<IReadOnlyList<SrdoSignatureChange>> FollowSignatures()
    {
        IReadOnlyDictionary<int, string> right = SrdoSignature.Right(Document);
        return () => [.. SrdoSignature.Outdated(Document, right).Select(Store).OfType<SrdoSignatureChange>()];

        SrdoSignatureChange? Store(Srdo srdo) => SrdoSignature.Store(Document, srdo);
    }

    // What the change says itself, and after it what became of the signatures.
    private static Func<EditKind, Func<ILocalizer, string>>? ReportOf(EditCommand command)
    {
        return command.Signatures.Count == 0 ? command.Report : WithSignatures;

        Func<ILocalizer, string> WithSignatures(EditKind kind)
        {
            Func<ILocalizer, string> signatures = SignatureReport(command.Signatures, kind);
            return command.Report?.Invoke(kind) is { } report ? l => $"{report(l)} {signatures(l)}" : signatures;
        }
    }

    private static Func<ILocalizer, string> SignatureReport(IReadOnlyList<SrdoSignatureChange> signatures, EditKind kind)
    {
        string srdos = string.Join(", ", signatures.Select(s => SrdoViewModel.TitleOf(s.Number)));
        string key = kind == EditKind.Undo ? "Status_SignaturesRestored" : "Status_SignaturesWritten";
        return l => l.Format(key, srdos);
    }

    // The signatures that followed the change; and with the first or the last SRDO, every object
    // offers other attributes.
    private void ReloadSafety(EditCommand command)
    {
        if (HasSrdos != _offeredSafety)
        {
            _offeredSafety = HasSrdos;
            foreach (ObjectEntryViewModel entry in _entries)
            {
                entry.Reload();
            }
        }

        foreach (SrdoSignatureChange signature in command.Signatures)
        {
            _byAddress[(SrdoSignature.Index, (byte)signature.Number)].Reload();
        }
    }

    private void ReloadSrdos()
    {
        OnPropertyChanged(nameof(HasSrdos));
        OnPropertyChanged(nameof(OffersSrdos));
        Srdos?.Reload();
    }
}
