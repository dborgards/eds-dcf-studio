using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>The <c>$NODEID</c> formulas: for every node-ID in a view of their own, and those that fail with the node-ID of a DCF.</content>
public sealed partial class DocumentViewModel : INodeIdHost
{
    /// <summary>
    /// <see langword="true"/> while the <c>$NODEID</c> formulas are shown, in the place the source,
    /// the PDOs and the profile objects would take: only one of them shows. Per document, and not
    /// kept between sessions.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOverview))]
    [NotifyPropertyChangedFor(nameof(NodeIdsReplaceOverview))]
    [NotifyPropertyChangedFor(nameof(PaneBesideTable))]
    public partial bool ShowNodeIds { get; set; }

    /// <summary>The formulas; <see langword="null"/> until they were shown for the first time.</summary>
    [ObservableProperty]
    public partial NodeIdsViewModel? NodeIds { get; private set; }

    /// <summary><see langword="true"/> while the formulas stand where the file overview was, beside the tree.</summary>
    public bool NodeIdsReplaceOverview => !IsTableView && ShowNodeIds;

    /// <summary>
    /// The warning beside the node-ID of a DCF whose <c>$NODEID</c> formulas have no result with it;
    /// empty when all have one. It is read from the document as it is, so it also stands there after
    /// the file was opened again.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNodeIdWarning))]
    public partial string NodeIdWarning { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="NodeIdWarning"/> has something to show.</summary>
    public bool HasNodeIdWarning => NodeIdWarning.Length > 0;

    string? INodeIdHost.NameOf(ushort index, byte? subIndex) => NameOf(index, subIndex ?? 0);

    [RelayCommand]
    private void OpenNodeIds() => ShowNodeIds = true;

    partial void OnShowNodeIdsChanged(bool value)
    {
        if (!value)
        {
            return;
        }

        ShowSource = false;
        ShowPdos = false;
        ShowProfile = false;
        ShowSrdos = false;
        if (NodeIds is { } shown)
        {
            shown.Reload();
        }
        else
        {
            NodeIds = new NodeIdsViewModel(this, _localizer);
        }

        NodeIds!.Select(SelectedEntry?.Index, SelectedEntry?.SubIndex);
    }

    // Every formula is evaluated 127 times, so only for a view that is in sight.
    private void ReloadNodeIds()
    {
        if (ShowNodeIds)
        {
            NodeIds!.Reload();
        }
    }

    private void UpdateNodeIdWarning()
    {
        IReadOnlyList<NodeIdFormula> unresolved = CommissionedNodeId() is { } nodeId
            ? NodeIdAnalysis.Unresolved(Document.ObjectDictionary, nodeId)
            : [];
        NodeIdWarning = unresolved.Count == 0
            ? string.Empty
            : _localizer.Format("Device_NodeIdUnresolved", CommissionedNodeId()!, unresolved.Count, NodeIdText.Addresses(unresolved));
    }
}
