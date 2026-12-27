using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>What the PDO view needs of the document it shows.</summary>
internal interface IPdoHost
{
    /// <summary>The document as it is now.</summary>
    DeviceDocument Document { get; }

    IReadOnlyList<ValidationIssueViewModel> Issues { get; }

    /// <summary>Whether the document can be changed and saved.</summary>
    bool CanEdit { get; }

    /// <summary>What the simulator needs beyond the document; <see langword="null"/> for a document that stands alone.</summary>
    PdoSimulatorTools? SimulatorTools { get; }

    /// <summary>The name of an object or sub-object; <see langword="null"/> when there is none.</summary>
    string? NameOf(ushort index, byte subIndex);

    /// <summary>The object or sub-object in the tree; <see langword="null"/> when there is none.</summary>
    ObjectEntryViewModel? ObjectAt(ushort index, byte? subIndex);

    /// <summary>Selects an object or sub-object.</summary>
    bool GoTo(ushort index, byte? subIndex);

    /// <summary>
    /// Makes a change of a mapping as one step of the history. Text that is still being typed is
    /// applied first; when that is refused, nothing happens.
    /// </summary>
    /// <param name="prepare">Prepares the change for the document as it then is; <see langword="null"/> when it no longer can be made.</param>
    /// <param name="description">The text of the step.</param>
    /// <returns>The change; <see langword="null"/> when none was made.</returns>
    PdoMappingChange? Change(Func<PdoMappingChange?> prepare, Func<ILocalizer, string> description);

    /// <summary>Stores the calculated signature of an SRDO as one step of the history; does nothing when it is stored already or cannot be.</summary>
    /// <param name="number">The number of the SRDO.</param>
    void StoreSignature(int number);
}

/// <content>Changes of PDO mappings, made in the PDO view.</content>
public sealed partial class DocumentViewModel : IPdoHost
{
    /// <summary>The other documents and the dialogs, for the PDO simulator.</summary>
    internal PdoSimulatorTools? SimulatorTools { get; init; }

    PdoSimulatorTools? IPdoHost.SimulatorTools => SimulatorTools;

    /// <summary>Whether the document describes a PDO, so that the simulator is offered.</summary>
    public bool HasPdos => PdoReader.Read(Document).Count > 0;

    /// <summary>Shows the PDO simulator, with the PDO whose parameter is selected or else the first one it can simulate. When there is none, the PDOs are shown, which say why.</summary>
    public void SimulatePdo()
    {
        ShowPdos = true;
        Pdos!.Simulate(SelectedEntry?.Index);
    }

    bool IPdoHost.CanEdit => History.IsEditable;

    string? IPdoHost.NameOf(ushort index, byte subIndex) => NameOf(index, subIndex);

    ObjectEntryViewModel? IPdoHost.ObjectAt(ushort index, byte? subIndex) => _byAddress.GetValueOrDefault((index, subIndex));

    PdoMappingChange? IPdoHost.Change(Func<PdoMappingChange?> prepare, Func<ILocalizer, string> description)
    {
        if (!History.IsEditable || !CommitBeforeOpeningAField() || prepare() is not { Changed.Count: > 0 } change)
        {
            return null;
        }

        // With an entry more or less in the mapping parameter the tree changes too. What is selected
        // stays so, so that the object can go into the next PDO as well; an entry that is gone leaves
        // the selection to the one before it, or to the mapping parameter.
        EntryAddress? selected = Address(SelectedEntry);
        EntryAddress? after = change.Removed is { } removed && selected is { SubIndex: { } sub } at && at.Index == change.MappingIndex && sub >= removed
            ? new EntryAddress(change.MappingIndex, removed > 1 ? (byte)(removed - 1) : null)
            : selected;
        History.Execute(change is { Added: null, Removed: null }
            ? new EditCommand(description, change.Apply, change.Revert)
            {
                Entries = [.. change.Changed.Order().Select(s => _byAddress[(change.MappingIndex, s)])],
            }
            : new EditCommand(description, change.Apply, change.Revert)
            {
                Structure = new StructureSelection(change.MappingIndex, after, selected),
            });
        return change;
    }
}
