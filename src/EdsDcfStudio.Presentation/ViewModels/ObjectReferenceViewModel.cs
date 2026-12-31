using System.Globalization;
using EdsDcfNet;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// A place that names an object, as a row that leads there: an entry that names it with its default
/// and its configured value is one row. All of its text is protocol terms, addresses and names from
/// the file, so it does not follow the language.
/// </summary>
public sealed class ObjectReferenceViewModel
{
    private readonly ObjectReference _reference;

    private ObjectReferenceViewModel(IReadOnlyList<ObjectReference> places, Func<ushort, byte?, string?> nameOf, bool hasSections)
    {
        _reference = places[0];
        HasEntry = _reference is { HolderIndex: not null, Module: null };
        CanGo = HasEntry || hasSections;
        Address = HolderAddress(_reference);
        Name = HasEntry ? nameOf(_reference.HolderIndex!.Value, _reference.HolderSubIndex) ?? string.Empty : string.Empty;
        string? keys = _reference.HolderIndex is null ? null : string.Join(", ", places.Select(p => p.Place));
        Detail = string.Join(" · ", new[] { Service(_reference), keys }.Where(t => t is not null));
        Target = TargetText(_reference);
    }

    /// <summary>Where the reference is: <c>0x1A00:01</c>, or the section where no object holds it.</summary>
    public string Address { get; }

    /// <summary>The name of the object that holds it; empty where none does.</summary>
    public string Name { get; }

    /// <summary><see langword="true"/> when <see cref="Name"/> has something to show.</summary>
    public bool HasName => Name.Length > 0;

    /// <summary>What it is, in the terms of CiA 301 and 306: <c>TPDO 1 · DefaultValue</c>.</summary>
    public string Detail { get; }

    /// <summary><see langword="true"/> when <see cref="Detail"/> has something to show.</summary>
    public bool HasDetail => Detail.Length > 0;

    /// <summary>What it names, as an address or a range of them, after an arrow.</summary>
    public string Target { get; }

    /// <summary>Whether the row leads somewhere: to the entry that holds it, or else to its line in the text.</summary>
    public bool CanGo { get; }

    /// <summary>Whether an entry of the object dictionary holds it, which can be selected.</summary>
    internal bool HasEntry { get; }

    internal ObjectReference Reference => _reference;

    internal ushort HolderIndex => _reference.HolderIndex.GetValueOrDefault();

    internal byte? HolderSubIndex => _reference.HolderSubIndex;

    /// <summary>One row for each place in <paramref name="references"/>.</summary>
    /// <param name="references">The places.</param>
    /// <param name="nameOf">The name of an object or sub-object.</param>
    /// <param name="hasSections">Whether the text of the file has sections, in which a place without an entry can be shown.</param>
    internal static IReadOnlyList<ObjectReferenceViewModel> Rows(
        IEnumerable<ObjectReference> references, Func<ushort, byte?, string?> nameOf, bool hasSections)
        => [.. references
            .GroupBy(r => r with { Place = r.HolderIndex is null || r.Kind == ObjectReferenceKind.ObjectLink ? r.Place : string.Empty })
            .Select(g => new ObjectReferenceViewModel([.. g], nameOf, hasSections))];

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(Address, Name, Detail, Target);

    private static string HolderAddress(ObjectReference reference)
    {
        if (reference.HolderIndex is not { } index)
        {
            return reference.Place;
        }

        string address = Text(index, reference.HolderSubIndex);
        return reference.Module is { } module ? string.Create(CultureInfo.InvariantCulture, $"M{module} {address}") : address;
    }

    private static string? Service(ObjectReference reference)
    {
        int index = reference.HolderIndex.GetValueOrDefault();
        return reference.Kind switch
        {
            ObjectReferenceKind.PdoMapping when index < 0x1800 => Numbered("RPDO", index - 0x1600),
            ObjectReferenceKind.PdoMapping => Numbered("TPDO", index - 0x1A00),
            ObjectReferenceKind.SrdoMapping => Numbered("SRDO", index - 0x1381),
            ObjectReferenceKind.ScannerList or ObjectReferenceKind.DispatchingList => "MPDO",
            ObjectReferenceKind.StructureMember => ObjectDescriptions.ObjectType(CanOpenObjectType.DefStruct),
            _ => null,
        };

        static string Numbered(string service, int offset) => string.Create(CultureInfo.InvariantCulture, $"{service} {offset + 1}");
    }

    private static string TargetText(ObjectReference reference)
    {
        string first = Text(reference.Index, reference.SubIndex);
        bool isRange = reference.LastIndex != reference.Index || reference.LastSubIndex != reference.SubIndex;
        return isRange ? $"→ {first} … {Text(reference.LastIndex, reference.LastSubIndex)}" : $"→ {first}";
    }

    private static string Text(ushort index, byte? subIndex)
        => subIndex is { } sub ? string.Create(CultureInfo.InvariantCulture, $"{ObjectDescriptions.Index(index)}:{sub:X2}") : ObjectDescriptions.Index(index);
}
