using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// The references inside a file that follow an object or sub-object that is moved: the entries of
/// PDO and SRDO mappings and of the lists of multiplexed PDOs, the members of a DEFSTRUCT, data types, <c>InvertedSRAD</c> and, for a whole object, the object links that name it
/// (docs/decisions/0017-object-lists-and-structure-changes.md). The values to write are taken when
/// this is made, so that <see cref="Apply"/> and <see cref="Revert"/> are exact.
/// </summary>
internal sealed class MoveReferences
{
    private readonly List<(Action Apply, Action Revert)> _steps = [];

    private readonly HashSet<(ushort Holder, byte? Sub, string Place)> _followed = [];

    private readonly ushort _index;
    private readonly byte? _subIndex;
    private readonly ushort _newIndex;
    private readonly byte? _newSubIndex;

    // The text a save would write before the move; made once, and only when a link has to be looked up.
    private Lazy<string?>? _written;

    private MoveReferences(ushort index, byte? subIndex, ushort newIndex, byte? newSubIndex)
        => (_index, _subIndex, _newIndex, _newSubIndex) = (index, subIndex, newIndex, newSubIndex);

    /// <summary>How many mapping and list entries, members, data types, links and values of <c>InvertedSRAD</c> follow.</summary>
    public int Count { get; private set; }

    /// <summary>
    /// Which references would follow a move of the object or sub-object to another place, wherever
    /// that is: the holder as it is addressed now and <see cref="ObjectReference.Place"/>. Changes nothing.
    /// </summary>
    public static IReadOnlySet<(ushort Holder, byte? Sub, string Place)> Followed(DeviceDocument document, ushort index, byte? subIndex)
    {
        CanOpenObject target = document.ObjectDictionary.Objects[index];
        if (subIndex is { } sub)
        {
            byte free = ObjectStructure.NextFreeSubIndex(document, target) ?? sub;
            return OfSubObject(document, target, sub, ObjectCopy.To(target.SubObjects[sub], free))._followed;
        }

        // Any free index will do, except that a mapping parameter or a list has to stay one: an entry
        // of its own that names it follows only then. A data type
        // gets a low one that CiA 301 leaves free, which every place that names it can take.
        ObjectReferenceKind? kind = ObjectReferences.ListKind(index);
        ushort other = Enumerable.Range(1, ushort.MaxValue).Select(i => (ushort)i)
            .Where(i => ObjectStructure.IsIndexFor(target.ObjectType, i) && !document.ObjectDictionary.Objects.ContainsKey(i))
            .OrderByDescending(i => ObjectReferences.ListKind(i) == kind)
            .ThenByDescending(i => ObjectReferences.IsDefinedByFile(i))
            .DefaultIfEmpty(index)
            .First();
        return OfObject(document, index, ObjectCopy.To(target, other))._followed;
    }

    public void Apply()
    {
        foreach ((Action apply, _) in _steps)
        {
            apply();
        }
    }

    public void Revert()
    {
        foreach ((_, Action revert) in _steps)
        {
            revert();
        }
    }

    /// <summary>For an object moved from <paramref name="index"/>; <paramref name="moved"/> is the copy that takes its place.</summary>
    /// <param name="document">The document.</param>
    /// <param name="index">The index the object leaves.</param>
    /// <param name="moved">The copy.</param>
    /// <param name="finalIndex">
    /// The index an object has in the end, where others move in the same step: whether its entries
    /// are a mapping or a list depends on that, not on which of them moves first.
    /// </param>
    public static MoveReferences OfObject(DeviceDocument document, ushort index, CanOpenObject moved, Func<ushort, ushort>? finalIndex = null)
    {
        finalIndex ??= i => i;
        var references = new MoveReferences(index, null, moved.Index, null);
        foreach (CanOpenObject holder in document.ObjectDictionary.Objects.Values.Where(o => o.Index != index).Append(moved))
        {
            // Below 1000h a mapping entry names a data type that fills a gap, not the object there; a
            // member of a DEFSTRUCT does name it.
            if (ObjectReferences.EntryKind(holder, finalIndex(holder.Index)) is { } kind
                && (index >= ObjectStructure.LowestIndex || kind == ObjectReferenceKind.StructureMember))
            {
                references.FollowEntries(document, holder, holder.SubObjects, kind);
            }

            references.FollowDataTypes(holder);
            references.FollowInverted(holder, holder.SubObjects.Values);
            references.FollowLinks(document, holder);
        }

        return references;
    }

    /// <summary>For a sub-object of <paramref name="target"/>; <paramref name="moved"/> is the copy that takes its place.</summary>
    public static MoveReferences OfSubObject(DeviceDocument document, CanOpenObject target, byte subIndex, CanOpenSubObject moved)
    {
        var references = new MoveReferences(target.Index, subIndex, target.Index, moved.SubIndex);
        foreach (CanOpenObject holder in document.ObjectDictionary.Objects.Values)
        {
            IEnumerable<KeyValuePair<byte, CanOpenSubObject>> entries = ReferenceEquals(holder, target)
                ? holder.SubObjects.Where(s => s.Key != subIndex).Append(KeyValuePair.Create(moved.SubIndex, moved))
                : holder.SubObjects;
            if (ObjectReferences.ListKind(holder.Index) is { } kind)
            {
                references.FollowEntries(document, holder, entries, kind);
            }

            references.FollowInverted(holder, entries.Select(e => e.Value));
        }

        return references;
    }

    // Sub-index 0 of a mapping parameter, list or DEFSTRUCT is the number of entries, FFh its structure.
    private void FollowEntries(
        DeviceDocument document, CanOpenObject holder, IEnumerable<KeyValuePair<byte, CanOpenSubObject>> entries, ObjectReferenceKind kind)
    {
        foreach (CanOpenSubObject entry in entries.Where(s => s.Key is not (0 or 0xFF)).Select(s => s.Value))
        {
            int before = _steps.Count;

            // The default values of a compact object are the object's own: writing another one for
            // an entry would add a section for it, and change how the file stores the object.
            if (!ObjectStructure.IsCompact(holder) && Rewritten(entry.DefaultValue, kind, entry.DataType) is { } defaultValue)
            {
                string? previous = entry.DefaultValue;
                _steps.Add((() => entry.DefaultValue = defaultValue, () => entry.DefaultValue = previous));
                Remember(holder, entry.SubIndex, ObjectReferences.DefaultValue);
            }

            if (document.Configuration is not null && Rewritten(entry.ParameterValue, kind, entry.DataType) is { } configured)
            {
                string? previous = entry.ParameterValue;
                _steps.Add((() => entry.ParameterValue = configured, () => entry.ParameterValue = previous));
                Remember(holder, entry.SubIndex, ObjectReferences.ParameterValue);
            }

            if (_steps.Count > before)
            {
                Count++;
            }
        }
    }

    // What CiA 301 defines at an index is no reference to the object there. So what names a type of the
    // file stays when that goes to such an index: it would mean the standard type from then on.
    private bool NamesDataType => ObjectReferences.IsDefinedByFile(_index) && ObjectReferences.IsDefinedByFile(_newIndex);

    // The entries of a compact object repeat its type in the model: they change with it, as one reference.
    private void FollowDataTypes(CanOpenObject holder)
    {
        if (!NamesDataType)
        {
            return;
        }

        ushort previous = _index, followed = _newIndex;
        bool compact = ObjectStructure.IsCompact(holder);
        if (holder.DataType == previous)
        {
            _steps.Add((() => holder.DataType = followed, () => holder.DataType = previous));
            Remember(holder, null, ObjectReferences.DataType);
            Count++;
        }

        foreach (CanOpenSubObject entry in holder.SubObjects.Values.Where(s => s.DataType == previous))
        {
            _steps.Add((() => entry.DataType = followed, () => entry.DataType = previous));
            if (!compact)
            {
                Remember(holder, entry.SubIndex, ObjectReferences.DataType);
                Count++;
            }
        }
    }

    // The entries of a compact object have no key of their own; writing one would add a section.
    private void FollowInverted(CanOpenObject holder, IEnumerable<CanOpenSubObject> entries)
    {
        Follow(holder.InvertedSrad, value => holder.InvertedSrad = value, null);
        foreach (CanOpenSubObject entry in ObjectStructure.IsCompact(holder) ? [] : entries)
        {
            Follow(entry.InvertedSrad, value => entry.InvertedSrad = value, entry.SubIndex);
        }

        void Follow(string? raw, Action<string?> write, byte? subIndex)
        {
            if (InvertedSrad.Parse(raw) is not { } named || named.Index != _index || (_subIndex is { } only && named.SubIndex != only))
            {
                return;
            }

            uint number = ((uint)_newIndex << 8) | (_newSubIndex ?? named.SubIndex);
            string followed = ValueNotation.WriteLike(number, raw!, CanOpenDataType.Unsigned32);
            _steps.Add((() => write(followed), () => write(raw)));
            Remember(holder, subIndex, ObjectDescriptions.InvertedSradKeyword);
            Count++;
        }
    }

    // What moves is remembered by the address it has before the move.
    private void Remember(CanOpenObject holder, byte? subIndex, string place)
        => _followed.Add((
            holder.Index == _newIndex ? _index : holder.Index,
            holder.Index == _index && Nullable.Equals(subIndex, _newSubIndex) ? _subIndex : subIndex,
            place));

    // The value that names the new address, in the notation of the old one; null for a value that
    // does not name the moved address, or is no number ($NODEID).
    private string? Rewritten(string? raw, ObjectReferenceKind kind, ushort? dataType)
    {
        if (kind == ObjectReferenceKind.StructureMember)
        {
            return RewrittenMember(raw, dataType);
        }

        if (kind is ObjectReferenceKind.ScannerList or ObjectReferenceKind.DispatchingList)
        {
            return RewrittenInList(raw, kind);
        }

        if (PdoMappingEntry.Parse(raw) is not { } mapped
            || mapped.Index != _index
            || (_subIndex is { } only && mapped.SubIndex != only))
        {
            return null;
        }

        uint value = ((uint)_newIndex << 16) | (uint)((_newSubIndex ?? mapped.SubIndex) << 8) | mapped.BitLength;
        return ValueNotation.WriteLike(value, raw!, CanOpenDataType.Unsigned32);
    }

    // An UNSIGNED8, as old implementations have it, cannot hold every index: such a member stays.
    private string? RewrittenMember(string? raw, ushort? dataType)
        => NamesDataType
            && ValueNotation.TryParseInteger(raw, out BigInteger number)
            && number == _index
            && (dataType != CanOpenDataType.Unsigned8 || _newIndex <= byte.MaxValue)
                ? ValueNotation.WriteLike(_newIndex, raw!, CanOpenDataType.Unsigned16)
                : null;

    // An entry of a list of multiplexed PDOs can name a block of sub-indices. The whole object takes the
    // block along; one sub-object cannot, because the block would lose or gain the others.
    private string? RewrittenInList(string? raw, ObjectReferenceKind kind)
    {
        if (!ValueNotation.TryParseInteger(raw, out BigInteger number)
            || ObjectReferences.Target(number, kind) is not { } named
            || named.Index != _index
            || (_subIndex is { } only && (named.First != only || named.Last != only)))
        {
            return null;
        }

        // Index and sub-index are 24 bits in a row, above the address in the sending device in a
        // dispatching list. The block size above them and everything below them stay.
        int shift = kind == ObjectReferenceKind.DispatchingList ? 32 : 0;
        BigInteger from = ((BigInteger)named.Index << 8) | named.First!.Value;
        BigInteger to = ((BigInteger)_newIndex << 8) | (_newSubIndex ?? named.First.Value);
        return ValueNotation.WriteLike(
            number + ((to - from) << shift), raw!, shift == 0 ? CanOpenDataType.Unsigned32 : CanOpenDataType.Unsigned64);
    }

    // EdsDcfNet writes a link it has to change from the model, as 0x and four upper-case digits. A
    // link that stands otherwise in the text is left as it is, since its notation would be lost; so
    // is every link of a section the model does not hold entry by entry, which cannot be saved when
    // changed. The text is the one a save would write now: the model keeps the sections of a DCF
    // nowhere else, and it holds what was changed since the file was read.
    private void FollowLinks(DeviceDocument document, CanOpenObject holder)
    {
        List<ushort> links = holder.ObjectLinks;
        if (!links.Contains(_index))
        {
            return;
        }

        // The moved object's section is written anew, like that of a document without a text.
        Dictionary<string, string>? written = null;
        if (holder.Index != _newIndex && document.SourceText is { } original)
        {
            // Where every link stands as the library writes it, or the file has no section yet, a save
            // writes each of them that way, whatever was changed: the text need not be made for that.
            Dictionary<string, string>? read = ObjectLinkList.SectionIn(original, holder.Index);
            if (read is not null && !(HoldsEveryLink(read, links) && IsAsTheLibraryWrites(read)))
            {
                _written ??= new Lazy<string?>(() => Updated(document, original));
                if (_written.Value is not { } text)
                {
                    return;
                }

                written = ObjectLinkList.SectionIn(text, holder.Index);
                if (written is not null && !HoldsEveryLink(written, links))
                {
                    return;
                }
            }
        }

        // The model of an EDS keeps the text of the section as well, which is kept in step.
        Dictionary<string, string>? kept = ObjectStructure.SectionsOf(document)
            .Where(s => ObjectLinkList.IsSection(s.Key, holder.Index))
            .Select(s => s.Value)
            .FirstOrDefault();
        for (int i = 0; i < links.Count; i++)
        {
            if (links[i] == _index
                && (written is null || string.Equals(written[ObjectLinkList.KeyOf(written, i + 1)!], ObjectDescriptions.Index(_index), StringComparison.Ordinal)))
            {
                FollowLink(links, i, kept);
                Remember(holder, null, ObjectReferences.LinkPlace(i));
            }
        }
    }

    private void FollowLink(List<ushort> links, int position, Dictionary<string, string>? kept)
    {
        ushort previous = _index, followed = _newIndex;
        _steps.Add((() => links[position] = followed, () => links[position] = previous));
        if (kept is not null && ObjectLinkList.KeyOf(kept, position + 1) is { } key && kept[key] is var text && text == ObjectDescriptions.Index(previous))
        {
            _steps.Add((() => kept[key] = ObjectDescriptions.Index(followed), () => kept[key] = text));
        }

        Count++;
    }

    // Null when the library cannot write the model into the text; a save fails then as well.
    private static string? Updated(DeviceDocument document, string original)
    {
        try
        {
            return document.DataSheet is { } sheet
                ? CanOpenFile.Eds.UpdateString(original, sheet)
                : CanOpenFile.Dcf.UpdateString(original, document.Configuration!);
        }
        catch (Exception ex) when (ex is WriteException or ModelValidationException or ArgumentException)
        {
            return null;
        }
    }

    private static bool IsAsTheLibraryWrites(Dictionary<string, string> section)
        => section.Where(e => !e.Key.Equals("ObjectLinks", StringComparison.OrdinalIgnoreCase))
            .All(e => ValueNotation.TryParseInteger(e.Value, out BigInteger number)
                && number >= 0 && number <= ushort.MaxValue
                && e.Value == ObjectDescriptions.Index((ushort)number));

    // Whether the section holds as many links as the model and as it declares. The library reads only
    // what is numbered from 1 and an index, so that then it is the same links.
    private static bool HoldsEveryLink(Dictionary<string, string> section, List<ushort> links)
        => section.TryGetValue("ObjectLinks", out string? declared)
            && ValueNotation.TryParseInteger(declared, out BigInteger count)
            && count == links.Count
            && section.Count - 1 == links.Count;
}
