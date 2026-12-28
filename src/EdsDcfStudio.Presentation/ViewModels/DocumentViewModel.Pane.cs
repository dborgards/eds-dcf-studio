using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>What shows beside the object dictionary: one view of the document at a time (docs/decisions/0055-view-bar.md).</summary>
public enum DocumentPane
{
    /// <summary>Nothing: the table has the whole width. Only while the table shows.</summary>
    None,

    /// <summary>The device and the sections of its file.</summary>
    Overview,

    /// <summary>What the PDOs carry.</summary>
    Pdos,

    /// <summary>The safety-relevant data objects.</summary>
    Srdos,

    /// <summary>The CAN identifiers the device uses.</summary>
    CanIds,

    /// <summary>What the device profile asks for.</summary>
    Profile,

    /// <summary>What the <c>$NODEID</c> formulas give for every node-ID.</summary>
    NodeIds,

    /// <summary>What is known about importing the file into other systems.</summary>
    Targets,

    /// <summary>The text of the file.</summary>
    Source,
}

/// <content>The view beside the object dictionary. Per document, and not kept between sessions.</content>
public sealed partial class DocumentViewModel
{
    /// <summary>The view that shows. Beside the tree there is always one; the table can also stand alone.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOverview))]
    [NotifyPropertyChangedFor(nameof(ShowPdos))]
    [NotifyPropertyChangedFor(nameof(ShowSrdos))]
    [NotifyPropertyChangedFor(nameof(OffersSrdos))]
    [NotifyPropertyChangedFor(nameof(ShowCanIds))]
    [NotifyPropertyChangedFor(nameof(ShowProfile))]
    [NotifyPropertyChangedFor(nameof(ShowNodeIds))]
    [NotifyPropertyChangedFor(nameof(ShowTargets))]
    [NotifyPropertyChangedFor(nameof(ShowSource))]
    [NotifyPropertyChangedFor(nameof(PaneBesideTable))]
    public partial DocumentPane Pane { get; set; } = DocumentPane.Overview;

    /// <summary><see langword="true"/> while the view stands in the centre, beside the tree.</summary>
    public bool PaneInCentre => !IsTableView;

    /// <summary><see langword="true"/> while the view has a column of its own, to the right of the table.</summary>
    public bool PaneBesideTable => IsTableView && Pane != DocumentPane.None;

    /// <summary>Whether the overview of the file shows.</summary>
    public bool ShowOverview => Pane == DocumentPane.Overview;

    /// <summary>Whether the PDOs show; turning it off goes back to the overview, or to the table alone.</summary>
    public bool ShowPdos { get => Pane == DocumentPane.Pdos; set => Show(DocumentPane.Pdos, value); }

    /// <summary>Whether the SRDOs show.</summary>
    public bool ShowSrdos { get => Pane == DocumentPane.Srdos; set => Show(DocumentPane.Srdos, value); }

    /// <summary>Whether the CAN identifiers show.</summary>
    public bool ShowCanIds { get => Pane == DocumentPane.CanIds; set => Show(DocumentPane.CanIds, value); }

    /// <summary>Whether the objects of the device profile show.</summary>
    public bool ShowProfile { get => Pane == DocumentPane.Profile; set => Show(DocumentPane.Profile, value); }

    /// <summary>Whether the <c>$NODEID</c> formulas show.</summary>
    public bool ShowNodeIds { get => Pane == DocumentPane.NodeIds; set => Show(DocumentPane.NodeIds, value); }

    /// <summary>Whether the check against target systems shows.</summary>
    public bool ShowTargets { get => Pane == DocumentPane.Targets; set => Show(DocumentPane.Targets, value); }

    /// <summary>Whether the text of the file shows.</summary>
    public bool ShowSource { get => Pane == DocumentPane.Source; set => Show(DocumentPane.Source, value); }

    private DocumentPane PaneAtRest => IsTableView ? DocumentPane.None : DocumentPane.Overview;

    private void Show(DocumentPane pane, bool show)
    {
        if (show)
        {
            Pane = pane;
        }
        else if (Pane == pane)
        {
            Pane = PaneAtRest;
        }
    }

    /// <summary>Shows a view, as the view bar does. Beside the table, the view that shows already is closed.</summary>
    /// <param name="pane">The view.</param>
    [RelayCommand]
    private void SelectPane(DocumentPane pane) => Pane = pane == Pane && IsTableView ? DocumentPane.None : pane;

    /// <summary>Closes the view beside the table; beside the tree the overview comes back.</summary>
    [RelayCommand]
    private void ClosePane() => Pane = PaneAtRest;

    // The table replaces the overview, as it says more about the objects; the tree needs something beside it.
    private void FitPaneTo(bool table)
    {
        if (Pane == (table ? DocumentPane.Overview : DocumentPane.None))
        {
            Pane = PaneAtRest;
        }
    }

    // A view is made when it shows for the first time, so that a document that never shows it does not pay for it.
    partial void OnPaneChanged(DocumentPane value)
    {
        RefreshTargetCheck();
        switch (value)
        {
            case DocumentPane.Overview:
                ReloadIdentity();
                break;
            case DocumentPane.Pdos:
                Pdos ??= new PdoMapViewModel(this, _localizer);
                Pdos.Select(SelectedEntry?.Index, SelectedEntry?.SubIndex);
                break;
            case DocumentPane.Srdos:
                Srdos ??= new SrdoMapViewModel(this, _localizer);
                Srdos.Select(SelectedEntry?.Index, SelectedEntry?.SubIndex);
                break;
            case DocumentPane.CanIds:
                CanIds ??= new CanIdsViewModel(this, _localizer);
                CanIds.Reload();
                CanIds.Select(SelectedEntry?.Index, SelectedEntry?.SubIndex);
                break;
            case DocumentPane.Profile:
                EnsureChecked();
                if (ProfileObjects is { } shown)
                {
                    shown.Reload();
                }
                else
                {
                    ProfileObjects = new ProfileViewModel(this, _localizer);
                }

                ProfileObjects!.Select(SelectedEntry?.Index);
                break;
            case DocumentPane.NodeIds:
                if (NodeIds is { } formulas)
                {
                    formulas.Reload();
                }
                else
                {
                    NodeIds = new NodeIdsViewModel(this, _localizer);
                }

                NodeIds!.Select(SelectedEntry?.Index, SelectedEntry?.SubIndex);
                break;
            case DocumentPane.Source:
                EnsureChecked();
                if (Source is null)
                {
                    Source = new SourceViewModel(Document, _documents, _localizer, _analysis) { ValidationOptions = _effectiveOptions, IsBehindEdits = _isTextStale };
                    Source.PropertyChanged += OnSourcePropertyChanged;
                    Source.RevealRequested += (_, line) => SourceRevealRequested?.Invoke(this, line);
                }

                ApplySelectionToSource(reveal: true);
                break;
        }
    }
}
