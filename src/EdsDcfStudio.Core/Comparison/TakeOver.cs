using System.Xml;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Comparison;

/// <summary>
/// Makes one difference of a comparison go away by bringing one document into line with the other
/// (docs/decisions/0024-differences-taken-over-and-checked.md): an object, a sub-object or another
/// section is added, removed, or given the attributes that differ.
/// </summary>
public static class TakeOver
{
    /// <summary>
    /// Whether <paramref name="entry"/> is something that can be taken over into a document of the
    /// format <paramref name="target"/>. <see cref="Prepare"/> can still refuse it, because a save
    /// would not keep it.
    /// </summary>
    /// <param name="entry">The difference.</param>
    /// <param name="source">The format of the document it is taken from.</param>
    /// <param name="target">The format of the document that changes.</param>
    public static bool IsOffered(ComparisonEntry entry, DeviceDescriptionFormat source, DeviceDescriptionFormat target)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Index is null
            ? SectionTakeOver.IsOffered(entry, target)
            : entry.Kind != DifferenceKind.Changed || entry.Attributes.Any(a => HasPlace(a, source, target));
    }

    /// <summary>
    /// The change of <paramref name="target"/> that makes it say what <paramref name="source"/>
    /// says about <paramref name="entries"/>. The change is tried and taken back again: it has only
    /// what the text a save would write, read again, says the same about.
    /// </summary>
    /// <param name="target">The document to change; it is as it was when this returns.</param>
    /// <param name="source">The other document; it is not changed.</param>
    /// <param name="entries">The differences. Of a changed entry only the attributes it lists are taken over.</param>
    /// <param name="render">The text a save of <paramref name="target"/> would write now (<see cref="IDeviceDocumentService.GetPendingText"/>).</param>
    /// <exception cref="DeviceDocumentException">The source cannot be brought into the target's format.</exception>
    public static TakeOverChange Prepare(
        DeviceDocument target, DeviceDocument source, IReadOnlyList<ComparisonEntry> entries, Func<DeviceDocument, PendingText> render)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(render);

        ComparisonEntry[] offered = [.. entries.Where(e => IsOffered(e, source.Format, target.Format))];
        if (source.Format.IsIni() != target.Format.IsIni())
        {
            source = DocumentComparison.Convert(source);
        }

        target.NoteTrial();
        HashSet<Statement> lostBefore = LostBySaving(target, render) ?? [];
        HashSet<ComparisonEntry> kept = [];
        Keep(offered);
        List<(Action Apply, Action Revert)> steps = Make(target, source, InOrder(kept), out IReadOnlyList<ComparisonEntry> taken);
        TakeOverChange change = new(steps, taken, [.. entries.Except(taken)]);
        change.Revert();
        return change;

        // Adds to what is kept those of the candidates that a save keeps together with it. When it does
        // not keep them all, they are tried in smaller groups, down to one alone: none is left out
        // because of another one that is left out itself.
        void Keep(IReadOnlyList<ComparisonEntry> candidates)
        {
            if (candidates.Count == 0)
            {
                return;
            }

            HashSet<Statement>? lost = TryOut(InOrder([.. kept, .. candidates]), out IReadOnlyList<ComparisonEntry> made);
            if (lost is { Count: 0 } && kept.IsSubsetOf(made))
            {
                kept.UnionWith(made);
                return;
            }

            if (candidates.Count == 1)
            {
                return;
            }

            // The objects and sections that lose something come last, so that the rest is one group.
            ILookup<bool, ComparisonEntry> groups = candidates.ToLookup(e => lost?.Any(l => l.IsAbout(e)) == true);
            if (groups.Count == 1)
            {
                groups = candidates.ToLookup(e => lost?.Any(l => l.IsBroughtBy(e)) == true);
            }

            if (groups.Count == 1 && groups.Contains(true))
            {
                // Each of them loses what it brings itself. Only an object can be the reason why its
                // sub-objects do; without one there is no use in trying again.
                HashSet<ushort?> objects = [.. candidates.Where(e => e.SubIndex is null && e.Index is not null).Select(e => e.Index)];
                groups = candidates.ToLookup(e => e.SubIndex is not null && objects.Contains(e.Index));
                if (groups.Count == 1)
                {
                    return;
                }
            }

            if (groups.Count == 1)
            {
                HashSet<ComparisonEntry> firstHalf = [.. candidates.Take(candidates.Count / 2)];
                groups = candidates.ToLookup(e => !firstHalf.Contains(e));
            }

            Keep([.. groups[false]]);
            Keep([.. groups[true]]);
        }

        // An object comes before its sub-objects, as in the comparison.
        ComparisonEntry[] InOrder(HashSet<ComparisonEntry> some) => [.. offered.Where(some.Contains)];

        // What a save would lose because of these entries; null when it could not write the file.
        HashSet<Statement>? TryOut(IReadOnlyList<ComparisonEntry> some, out IReadOnlyList<ComparisonEntry> made)
        {
            List<(Action Apply, Action Revert)> tried = Make(target, source, some, out made);
            try
            {
                HashSet<Statement>? lost = tried.Count == 0 ? [] : LostBySaving(target, render);

                // A value that a save already lost before the change is not held against it.
                lost?.ExceptWith(lostBefore);
                return lost;
            }
            finally
            {
                new TakeOverChange(tried, made, []).Revert();
            }
        }
    }

    // Makes the changes one after the other, because each one starts from what the one before left.
    private static List<(Action Apply, Action Revert)> Make(
        DeviceDocument target, DeviceDocument source, IReadOnlyList<ComparisonEntry> entries, out IReadOnlyList<ComparisonEntry> taken)
    {
        List<(Action Apply, Action Revert)> steps = [];
        List<ComparisonEntry> made = [];
        foreach (ComparisonEntry entry in entries)
        {
            if (Step(target, source, entry) is { } step)
            {
                step.Apply();
                steps.Add(step);
                made.Add(entry);
            }
            else if (entry.Index is { } index && made.Exists(e => e.Index == index && e.SubIndex is null) && !Differs(target, source, entry))
            {
                made.Add(entry); // It came with the object.
            }
        }

        taken = made;
        return steps;
    }

    private static (Action Apply, Action Revert)? Step(DeviceDocument target, DeviceDocument source, ComparisonEntry entry)
    {
        if (entry.Index is not { } index)
        {
            try
            {
                return SectionTakeOver.Prepare(target, source, entry);
            }
            catch (DeviceDocumentException)
            {
                return null; // What was taken over before it cannot be written.
            }
        }

        StructureChange? change = entry.SubIndex is { } subIndex
            ? ForSubObject(target, source, entry, index, subIndex)
            : ForObject(target, source, entry, index);
        return change is not null && ChangesSomething(target, source, change, index) ? (change.Apply, change.Revert) : null;
    }

    private static bool Differs(DeviceDocument target, DeviceDocument source, ComparisonEntry entry)
        => ObjectComparison.CompareObject(target, source, !target.Format.IsIni(), entry.Index!.Value).Any(e => e.SubIndex == entry.SubIndex);

    // What a node is configured with has no place in the description of the device type.
    private static bool HasPlace(AttributeDifference attribute, DeviceDescriptionFormat source, DeviceDescriptionFormat target)
        => attribute.Name != "ParameterValue" || target.IsConfiguration() || !source.IsConfiguration();

    private static StructureChange? ForObject(DeviceDocument target, DeviceDocument source, ComparisonEntry entry, ushort index)
    {
        CanOpenObject? theirs = source.ObjectDictionary.Objects.GetValueOrDefault(index);
        CanOpenObject? ours = target.ObjectDictionary.Objects.GetValueOrDefault(index);
        if (theirs is null || ours is null)
        {
            if (entry.Kind == DifferenceKind.Changed || (theirs is null && ours is null))
            {
                return null;
            }

            if (theirs is null)
            {
                return ObjectStructure.RemoveObject(target, index);
            }

            // Sections of the file that the library did not read as this object would be overwritten.
            return ObjectStructure.SectionsOf(target).Keys.Any(s => ObjectStructure.BelongsTo(s, index))
                ? null
                : WithList(target, source, ObjectStructure.AddObject(target, Adapted(theirs, source, target)), index);
        }

        if (entry.Kind != DifferenceKind.Changed)
        {
            return null;
        }

        // Another object type has other sub-objects and other attributes: the object as a whole.
        CanOpenObject changed;
        if (theirs.ObjectType != ours.ObjectType && entry.Attributes.Any(a => a.Name == "ObjectType"))
        {
            changed = Adapted(theirs, source, target);
        }
        else
        {
            changed = WithSameSubObjects(ours);
            foreach (AttributeDifference attribute in entry.Attributes.Where(a => HasPlace(a, source.Format, target.Format)))
            {
                CopyAttribute(attribute.Name, theirs, changed, source, target);
            }

            if (ObjectStructure.IsCompact(ours))
            {
                UpdateElements(ours, changed);
            }
        }

        StructureChange replace = Replace(target, ours, changed, null);
        return entry.Attributes.Any(a => a.Name == AttributeDifference.ObjectList) ? WithList(target, source, replace, index) : replace;
    }

    // The file does not list the elements of a compact array: the library makes them up from the
    // array when it reads the file. What they had from it before, they have from it afterwards.
    private static void UpdateElements(CanOpenObject before, CanOpenObject after)
    {
        foreach ((byte subIndex, CanOpenSubObject element) in before.SubObjects.Where(s => s.Key != 0))
        {
            CanOpenSubObject updated = ObjectCopy.To(element, subIndex);
            updated.DataType = element.DataType == before.DataType ? after.DataType ?? 0 : element.DataType;
            updated.AccessType = element.AccessType == before.AccessType ? after.AccessType : element.AccessType;
            updated.DefaultValue = element.DefaultValue == before.DefaultValue ? after.DefaultValue : element.DefaultValue;
            updated.PdoMappingMode = element.PdoMappingMode == before.PdoMappingMode ? after.PdoMappingMode : element.PdoMappingMode;
            after.SubObjects[subIndex] = updated;
        }
    }

    private static StructureChange? ForSubObject(DeviceDocument target, DeviceDocument source, ComparisonEntry entry, ushort index, byte subIndex)
    {
        if (!target.ObjectDictionary.Objects.TryGetValue(index, out CanOpenObject? owner)
            || !source.ObjectDictionary.Objects.TryGetValue(index, out CanOpenObject? sourceOwner))
        {
            return null;
        }

        CanOpenSubObject? theirs = sourceOwner.SubObjects.GetValueOrDefault(subIndex);
        CanOpenSubObject? ours = owner.SubObjects.GetValueOrDefault(subIndex);
        if (theirs is not null && ours is not null)
        {
            if (entry.Kind != DifferenceKind.Changed)
            {
                return null;
            }

            CanOpenSubObject changed = ObjectCopy.To(ours, subIndex);
            foreach (AttributeDifference attribute in entry.Attributes.Where(a => HasPlace(a, source.Format, target.Format)))
            {
                CopyAttribute(attribute.Name, theirs, changed, source, target);
            }

            // The comparison showed the limit that holds for the element, which a compact array states once for all.
            (string? low, string? high) = ObjectComparison.Limits(sourceOwner, subIndex, theirs);
            if (entry.Attributes.Any(a => a.Name == "LowLimit"))
            {
                changed.LowLimit = low;
            }

            if (entry.Attributes.Any(a => a.Name == "HighLimit"))
            {
                changed.HighLimit = high;
            }

            CanOpenObject changedOwner = WithSameSubObjects(owner);
            changedOwner.SubObjects[subIndex] = changed;
            return Replace(target, owner, changedOwner, subIndex);
        }

        if (entry.Kind == DifferenceKind.Changed)
        {
            return null;
        }

        if (theirs is not null)
        {
            if (!ObjectStructure.CanInsertSubObject(target, owner, subIndex))
            {
                return null;
            }

            // With the limits that hold for it in the source, which a compact array states once for all.
            CanOpenSubObject inserted = Adapted(theirs, source, target);
            (inserted.LowLimit, inserted.HighLimit) = ObjectComparison.Limits(sourceOwner, subIndex, theirs);
            return ObjectStructure.InsertSubObject(target, owner, inserted);
        }

        return ours is not null && ObjectStructure.CanRemoveSubObject(owner, subIndex)
            ? ObjectStructure.RemoveSubObject(target, owner, subIndex)
            : null;
    }

    private static StructureChange Replace(DeviceDocument document, CanOpenObject original, CanOpenObject changed, byte? subIndex)
        => new(
            original.Index,
            subIndex,
            () => document.ObjectDictionary.Objects[original.Index] = changed,
            () => document.ObjectDictionary.Objects[original.Index] = original);

    // After the change the target lists the object where the source does.
    private static StructureChange WithList(DeviceDocument target, DeviceDocument source, StructureChange change, ushort index)
    {
        List<ushort>[] lists = ObjectStructure.Lists(target.ObjectDictionary);
        bool[] wanted = [.. ObjectStructure.Lists(source.ObjectDictionary).Select(l => l.Contains(index))];
        ushort[][] before = [];
        return new StructureChange(
            index,
            null,
            () =>
            {
                change.Apply();
                before = [.. lists.Select(l => l.ToArray())];
                for (int i = 0; i < lists.Length; i++)
                {
                    if (!wanted[i])
                    {
                        lists[i].RemoveAll(entry => entry == index);
                    }
                    else if (!lists[i].Contains(index))
                    {
                        lists[i].Add(index);
                    }
                }
            },
            () =>
            {
                for (int i = 0; i < lists.Length; i++)
                {
                    lists[i].Clear();
                    lists[i].AddRange(before[i]);
                }

                change.Revert();
            });
    }

    // A new object that says what the original says and holds the very same sub-objects.
    private static CanOpenObject WithSameSubObjects(CanOpenObject original)
    {
        CanOpenObject copy = ObjectCopy.To(original, original.Index);
        foreach ((byte subIndex, CanOpenSubObject sub) in original.SubObjects)
        {
            copy.SubObjects[subIndex] = sub;
        }

        return copy;
    }

    // A copy for the target: a configuration gets the values of the node, a device type gets none.
    private static CanOpenObject Adapted(CanOpenObject original, DeviceDocument source, DeviceDocument target)
    {
        CanOpenObject copy = ObjectCopy.To(original, original.Index);
        if (source.Format.IsConfiguration() != target.Format.IsConfiguration())
        {
            if (copy.SubObjects.Count == 0)
            {
                copy.ParameterValue = ValueFor(target, copy.ParameterValue, copy.DefaultValue, copy.DataType);
            }

            if (!target.Format.IsConfiguration())
            {
                copy.ParameterValue = null;
                copy.Denotation = null;
                copy.ParamRefd = null;
                copy.UploadFile = null;
                copy.DownloadFile = null;
            }

            RemoveConfigurationKeys(copy.RemainingEntries);

            foreach (byte subIndex in copy.SubObjects.Keys.ToArray())
            {
                copy.SubObjects[subIndex] = Adapted(copy.SubObjects[subIndex], source, target);
            }
        }

        return copy;
    }

    private static CanOpenSubObject Adapted(CanOpenSubObject original, DeviceDocument source, DeviceDocument target)
    {
        CanOpenSubObject copy = ObjectCopy.To(original, original.SubIndex);
        if (source.Format.IsConfiguration() != target.Format.IsConfiguration())
        {
            copy.ParameterValue = ValueFor(target, copy.ParameterValue, copy.DefaultValue, copy.DataType);
            if (!target.Format.IsConfiguration())
            {
                copy.Denotation = null;
                copy.ParamRefd = null;
            }

            RemoveConfigurationKeys(copy.RemainingEntries);
        }

        return copy;
    }

    private static void RemoveConfigurationKeys(IDictionary<string, string> entries)
    {
        foreach (string key in entries.Keys.Where(ObjectComparison.IsOfConfiguration).ToArray())
        {
            entries.Remove(key);
        }
    }

    private static string? ValueFor(DeviceDocument target, string? configured, string? defaultValue, ushort? dataType)
        => target.Configuration is not null ? DcfFromEds.ConfiguredValue(configured, defaultValue, dataType, target.NodeId ?? 0) : null;

    private static string? ConfiguredValue(
        string? configured, string? defaultValue, ushort? dataType, DeviceDocument source, DeviceDocument target)
        => source.Format.IsConfiguration() ? configured : ValueFor(target, configured, defaultValue, dataType) ?? configured;

    private static void CopyAttribute(string name, CanOpenObject from, CanOpenObject to, DeviceDocument source, DeviceDocument target)
    {
        switch (name)
        {
            case AttributeDifference.ObjectList or "ObjectType":
                break; // Neither is an attribute on its own; see ForObject.
            case "ParameterName":
                to.ParameterName = from.ParameterName;
                break;
            case "DataType":
                to.DataType = from.DataType;
                break;
            case "AccessType":
                to.AccessType = from.AccessType;
                break;
            case "DefaultValue":
                to.DefaultValue = from.DefaultValue;
                break;
            case "LowLimit":
                to.LowLimit = from.LowLimit;
                break;
            case "HighLimit":
                to.HighLimit = from.HighLimit;
                break;
            case "PDOMapping":
                to.PdoMappingMode = from.PdoMappingMode;
                break;
            case "ParameterValue":
                to.ParameterValue = ConfiguredValue(from.ParameterValue, from.DefaultValue, from.DataType, source, target);
                break;
            case ObjectDescriptions.ObjFlagsKeyword:
                to.ObjFlags = from.ObjFlags;
                break;
            case "ObjectLinks":
                to.ObjectLinks.Clear();
                to.ObjectLinks.AddRange(from.ObjectLinks);
                break;
            case ObjectDescriptions.DenotationKeyword:
                to.Denotation = from.Denotation;
                break;
            case ObjectDescriptions.UploadFileKeyword:
                to.UploadFile = from.UploadFile;
                break;
            case ObjectDescriptions.DownloadFileKeyword:
                to.DownloadFile = from.DownloadFile;
                break;
            case "ParamRefd":
                to.ParamRefd = from.ParamRefd;
                break;
            case "SRDOMapping":
                to.SrdoMapping = from.SrdoMapping;

                // Set last: the value alone would state the key, also where the source has none.
                to.SrdoMappingSpecified = from.SrdoMappingSpecified;
                break;
            case "InvertedSRAD":
                to.InvertedSrad = from.InvertedSrad;
                break;
            case "uniqueIDRef":
                to.UniqueIdRef = from.UniqueIdRef;
                break;
            default:
                CopyEntry(name, from.RemainingEntries, to.RemainingEntries);
                break;
        }
    }

    private static void CopyAttribute(string name, CanOpenSubObject from, CanOpenSubObject to, DeviceDocument source, DeviceDocument target)
    {
        switch (name)
        {
            case "ParameterName":
                to.ParameterName = from.ParameterName;
                break;
            case "ObjectType":
                to.ObjectType = from.ObjectType;
                break;
            case "DataType":
                to.DataType = from.DataType;
                break;
            case "AccessType":
                to.AccessType = from.AccessType;
                break;
            case "DefaultValue":
                to.DefaultValue = from.DefaultValue;
                break;
            case "LowLimit":
                to.LowLimit = from.LowLimit;
                break;
            case "HighLimit":
                to.HighLimit = from.HighLimit;
                break;
            case "PDOMapping":
                to.PdoMappingMode = from.PdoMappingMode;
                break;
            case "ParameterValue":
                to.ParameterValue = ConfiguredValue(from.ParameterValue, from.DefaultValue, from.DataType, source, target);
                break;
            case ObjectDescriptions.ObjFlagsKeyword:
                to.ObjFlags = from.ObjFlags;
                break;
            case ObjectDescriptions.DenotationKeyword:
                to.Denotation = from.Denotation;
                break;
            case "ParamRefd":
                to.ParamRefd = from.ParamRefd;
                break;
            case "SRDOMapping":
                to.SrdoMapping = from.SrdoMapping;

                // Set last: the value alone would state the key, also where the source has none.
                to.SrdoMappingSpecified = from.SrdoMappingSpecified;
                break;
            case "InvertedSRAD":
                to.InvertedSrad = from.InvertedSrad;
                break;
            case "uniqueIDRef":
                to.UniqueIdRef = from.UniqueIdRef;
                break;
            default:
                CopyEntry(name, from.RemainingEntries, to.RemainingEntries);
                break;
        }
    }

    // A key the library does not interpret; keys are compared without their case.
    private static void CopyEntry(string name, IDictionary<string, string> from, IDictionary<string, string> to)
    {
        foreach (string key in to.Keys.Where(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            to.Remove(key);
        }

        foreach ((string key, string value) in from.Where(e => e.Key.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            to[key] = value;
        }
    }

    // A difference can stay although the value was taken over, when the two sides do not agree on the
    // data type. Taking it over once more would be an edit that changes nothing.
    private static bool ChangesSomething(DeviceDocument target, DeviceDocument source, StructureChange change, ushort index)
    {
        HashSet<Statement> before = Differences();
        change.Apply();
        try
        {
            return !Differences().SetEquals(before);
        }
        finally
        {
            change.Revert();
        }

        HashSet<Statement> Differences() => Statements(ObjectComparison.CompareObject(target, source, !target.Format.IsIni(), index));
    }

    // What the model says and the text a save would write does not; null when nothing can be written or read.
    private static HashSet<Statement>? LostBySaving(DeviceDocument document, Func<DeviceDocument, PendingText> render)
    {
        if (render(document) is not { Text: { } text, Error: null })
        {
            return null;
        }

        try
        {
            return Statements(DocumentComparison.Compare(document, FormatConversion.Read(text, document.FileName, document.Format)));
        }
        catch (Exception ex) when (ex is DeviceDocumentException or ModelValidationException or EdsParseException or XmlException or FormatException)
        {
            return null;
        }
    }

    private static HashSet<Statement> Statements(IEnumerable<ComparisonEntry> entries)
        =>
        [
            .. entries.SelectMany(e => e.Attributes
                .Select(a => (a.Name, a.Left))
                .DefaultIfEmpty(($"({e.Kind})", string.Empty))
                .Select(a => new Statement(e.Index, e.SubIndex, e.Index is null ? e.Name : string.Empty, a.Item1, a.Item2))),
        ];

    // What the left document says in one place.
    private readonly record struct Statement(ushort? Index, byte? SubIndex, string Section, string Attribute, string Value)
    {
        public bool IsAbout(ComparisonEntry entry)
            => Index is null ? entry.Index is null && Section.Equals(entry.Name, StringComparison.OrdinalIgnoreCase) : entry.Index == Index;

        // Whether it is a value that taking over the entry puts in this place.
        public bool IsBroughtBy(ComparisonEntry entry)
        {
            string attribute = Attribute;
            return IsAbout(entry) && entry.SubIndex == SubIndex
                && (entry.Kind != DifferenceKind.Changed || entry.Attributes.Any(a => a.Name.Equals(attribute, StringComparison.OrdinalIgnoreCase)));
        }
    }
}
