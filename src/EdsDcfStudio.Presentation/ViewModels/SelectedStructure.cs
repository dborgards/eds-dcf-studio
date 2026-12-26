using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// What can be removed, duplicated and moved of the selected rows. Worked out when it is asked for
/// the first time: with a large selection that takes a moment.
/// </summary>
/// <param name="document">Gives the document as it is when something is asked for.</param>
/// <param name="selected">Gives the selected entries at that time.</param>
internal sealed class SelectedStructure(Func<DeviceDocument> document, Func<IReadOnlyList<EntryAddress>> selected)
{
    private readonly Lazy<IReadOnlyList<EntryAddress>> _removable = new(() => StructureBatch.Removable(document(), selected()));
    private readonly Lazy<IReadOnlyList<EntryAddress>> _duplicable = new(() => StructureBatch.Duplicable(document(), selected()));
    private readonly Lazy<IReadOnlyList<EntryAddress>> _movable = new(() => StructureBatch.Movable(document(), selected()));

    internal IReadOnlyList<EntryAddress> Removable => _removable.Value;

    internal IReadOnlyList<EntryAddress> Duplicable => _duplicable.Value;

    internal IReadOnlyList<EntryAddress> Movable => _movable.Value;
}
