using System.Xml;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Comparison;

/// <summary>
/// Makes one difference of a comparison go away by bringing one document into line with the other
/// (docs/decisions/0024-differences-taken-over-and-checked.md): an object or sub-object is added,
/// removed, or given the attributes that differ.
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
        return entry.Index is not null
            && (entry.Kind != DifferenceKind.Changed || entry.Attributes.Any(a => HasPlace(a, source, target)));
    }

    /// <summary>
    /// The change of <paramref name="target"/> that makes it say what <paramref name="source"/>
    /// says about <paramref name="entry"/>. The change is tried and taken back again: it is
    /// returned only when the text a save would write, read again, says the same.
    /// </summary>
    /// <param name="target">The document to change; it is as it was when this returns.</param>
    /// <param name="source">The other document; it is not changed.</param>
    /// <param name="entry">The difference. Of a changed entry only the attributes it lists are taken over.</param>
    /// <param name="render">The text a save of <paramref name="target"/> would write now (<see cref="IDeviceDocumentService.GetPendingText"/>).</param>
    /// <returns><see langword="null"/> when the difference cannot be taken over, or is not there any more.</returns>
    /// <exception cref="DeviceDocumentException">The source cannot be brought into the target's format.</exception>
    public static StructureChange? Prepare(
        DeviceDocument target, DeviceDocument source, ComparisonEntry entry, Func<DeviceDocument, PendingText> render)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(render);
        if (entry.Index is not { } index || !IsOffered(entry, source.Format, target.Format))
        {
            return null;
        }

        if (source.Format.IsIni() != target.Format.IsIni())
        {
            source = DocumentComparison.Convert(source);
        }

        StructureChange? change = entry.SubIndex is { } subIndex
            ? ForSubObject(target, source, entry, index, subIndex)
            : ForObject(target, source, entry, index);
        return change is not null && ChangesSomething(target, source, change, index) && IsKept(target, change, index, render) ? change : null;
    }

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
            return ObjectStructure.CanInsertSubObject(target, owner, subIndex)
                ? ObjectStructure.InsertSubObject(target, owner, Adapted(theirs, source, target))
                : null;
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
        => target.Commissioning is { } node ? DcfFromEds.ConfiguredValue(configured, defaultValue, dataType, node.NodeId) : null;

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
        HashSet<(byte?, string, string)> before = Places(Differences());
        change.Apply();
        try
        {
            return !Places(Differences()).SetEquals(before);
        }
        finally
        {
            change.Revert();
        }

        IEnumerable<ComparisonEntry> Differences()
            => ObjectComparison.Compare(target, source, !target.Format.IsIni()).Where(e => e.Index == index);
    }

    // Tries the change: what a save would write has to say about the object what the model says.
    // A value that a save already lost before the change is not held against it.
    private static bool IsKept(DeviceDocument target, StructureChange change, ushort index, Func<DeviceDocument, PendingText> render)
    {
        IReadOnlyList<ComparisonEntry>? lost;
        change.Apply();
        try
        {
            lost = LostBySaving(target, index, render);
        }
        finally
        {
            change.Revert();
        }

        if (lost is not { Count: > 0 })
        {
            return lost is not null;
        }

        return Places(lost).IsSubsetOf(Places(LostBySaving(target, index, render) ?? []));
    }

    // Where the left document differs, and what it says there.
    private static HashSet<(byte? SubIndex, string Name, string Value)> Places(IEnumerable<ComparisonEntry> entries)
        => [.. entries.SelectMany(e => e.Attributes.Select(a => (e.SubIndex, a.Name, a.Left)).DefaultIfEmpty((e.SubIndex, $"({e.Kind})", string.Empty)))];

    // The differences at the index between the model and what a save would write; null when nothing can be written or read.
    private static IReadOnlyList<ComparisonEntry>? LostBySaving(DeviceDocument document, ushort index, Func<DeviceDocument, PendingText> render)
    {
        if (render(document) is not { Text: { } text, Error: null })
        {
            return null;
        }

        try
        {
            DeviceDocument written = FormatConversion.Read(text, document.FileName, document.Format);
            return [.. ObjectComparison.Compare(document, written, !document.Format.IsIni()).Where(e => e.Index == index)];
        }
        catch (Exception ex) when (ex is ModelValidationException or EdsParseException or XmlException or FormatException)
        {
            return null;
        }
    }
}
