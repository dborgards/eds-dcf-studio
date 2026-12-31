using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>An object that can be inserted from another document.</summary>
/// <param name="Index">The index of the object.</param>
/// <param name="Name">Its parameter name.</param>
/// <param name="SubObjectCount">The number of its sub-objects.</param>
/// <param name="IsPresent">Whether the target has an object at that index already; it is never replaced.</param>
public sealed record InsertableObject(ushort Index, string Name, int SubObjectCount, bool IsPresent);

/// <summary>
/// Objects that are used in more than one device: chosen objects are saved as an EDS that holds
/// nothing else, and objects of any device description are inserted into another one
/// (docs/decisions/0027-object-groups-are-eds-files.md).
/// </summary>
public static class ObjectGroup
{
    /// <summary>A new EDS with copies of the objects at <paramref name="indexes"/>, sub-objects included.</summary>
    /// <param name="source">The document the objects are in; it is not changed.</param>
    /// <param name="indexes">The objects; an index without an object is left out.</param>
    /// <param name="fileName">The file name the group is given.</param>
    /// <exception cref="DeviceDocumentException">The objects of an XDD or XDC cannot be brought into an EDS.</exception>
    public static DeviceDocument Create(DeviceDocument source, IEnumerable<ushort> indexes, string fileName)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(indexes);

        DeviceDocument group = Copy(source, indexes, fileName, keepsConfiguration: false);

        // Text of the file, not of the UI.
        group.FileInfo.Description = $"Objects of {source.FileName}";
        return group;
    }

    /// <summary>
    /// A new EDS, or a DCF where what a node was configured with is to be kept, with copies of the
    /// objects at <paramref name="indexes"/>. Object links are left out: they can name objects that
    /// are not copied.
    /// </summary>
    internal static DeviceDocument Copy(DeviceDocument source, IEnumerable<ushort> indexes, string fileName, bool keepsConfiguration)
    {
        DeviceDocument ini = source.Format.IsIni() ? source : DocumentComparison.Convert(source);
        Dictionary<ushort, CanOpenObject> from = ini.ObjectDictionary.Objects;
        CanOpenObject[] copies = [.. indexes.Distinct().Order().Where(from.ContainsKey).Select(index => ObjectCopy.To(from[index], index))];
        foreach (CanOpenObject copy in copies)
        {
            copy.ObjectLinks.Clear();
            if (!keepsConfiguration)
            {
                ForgetConfiguration(copy);
            }
        }

        return Of(copies, fileName, keepsConfiguration ? ini.Configuration : null);
    }

    /// <summary>A new document with these objects: a DCF for the node of <paramref name="configuration"/>, or an EDS without one.</summary>
    internal static DeviceDocument Of(IEnumerable<CanOpenObject> objects, string fileName, DeviceConfigurationFile? configuration)
    {
        DeviceDocument made;
        if (configuration is null)
        {
            made = DeviceDocument.ForNewDataSheet(fileName, new ElectronicDataSheet());
        }
        else
        {
            var node = new DeviceConfigurationFile();
            StatedNodeId.Set(node.DeviceCommissioning, configuration.DeviceCommissioning.NodeId, StatedNodeId.IsAssumed(configuration.DeviceCommissioning));
            StatedBitRate.Copy(node.DeviceCommissioning, configuration.DeviceCommissioning);
            made = DeviceDocument.ForNewConfiguration(fileName, node);
        }

        made.FileInfo.FileName = fileName;
        foreach (CanOpenObject item in objects)
        {
            ObjectStructure.AddObject(made, item).Apply();
        }

        return made;
    }

    /// <summary>What <paramref name="source"/> has to offer to <paramref name="target"/>, by index.</summary>
    public static IReadOnlyList<InsertableObject> Offer(DeviceDocument target, DeviceDocument source)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(source);
        return
        [
            .. source.ObjectDictionary.Objects.Values
                .OrderBy(o => o.Index)
                .Select(o => new InsertableObject(o.Index, o.ParameterName, o.SubObjects.Count, target.ObjectDictionary.Objects.ContainsKey(o.Index))),
        ];
    }

    /// <summary>
    /// The change of <paramref name="target"/> that adds the objects at <paramref name="indexes"/>
    /// as <paramref name="source"/> has them. Objects the target has already are left out. Like
    /// every take-over it was tried: it holds only what a save keeps.
    /// </summary>
    /// <param name="target">The document to change; it is as it was when this returns.</param>
    /// <param name="source">The document the objects are in; it is not changed.</param>
    /// <param name="indexes">The objects to insert.</param>
    /// <param name="render">The text a save of <paramref name="target"/> would write now (<see cref="IDeviceDocumentService.GetPendingText"/>).</param>
    /// <exception cref="DeviceDocumentException">The source cannot be brought into the target's format.</exception>
    public static TakeOverChange PrepareInsert(
        DeviceDocument target, DeviceDocument source, IReadOnlyCollection<ushort> indexes, Func<DeviceDocument, PendingText> render)
    {
        ArgumentNullException.ThrowIfNull(indexes);
        return TakeOver.Prepare(
            target,
            source,
            [
                .. Offer(target, source)
                    .Where(o => !o.IsPresent && indexes.Contains(o.Index))
                    .Select(o => new ComparisonEntry(DifferenceKind.Added, o.Index, null, o.Name, DifferenceCategory.Structure, [], o.SubObjectCount)),
            ],
            render);
    }

    // An EDS describes a kind of device; what one node was configured with is not part of it.
    private static void ForgetConfiguration(CanOpenObject copy)
    {
        copy.ParameterValue = null;
        copy.Denotation = null;
        copy.UploadFile = null;
        copy.DownloadFile = null;
        foreach (CanOpenSubObject sub in copy.SubObjects.Values)
        {
            sub.ParameterValue = null;
            sub.Denotation = null;
        }
    }
}
