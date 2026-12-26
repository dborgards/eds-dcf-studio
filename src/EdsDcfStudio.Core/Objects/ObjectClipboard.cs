using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// Objects on their way through the clipboard: written as the text of an EDS or DCF that holds
/// nothing else, read again, and given other indexes where theirs are taken
/// (docs/decisions/0047-copied-objects-and-replaced-texts.md).
/// </summary>
public static class ObjectClipboard
{
    // The first line says how to read the rest; what is on the clipboard comes from any copy of the application.
    private const string DataSheetMark = "EDS";
    private const string ConfigurationMark = "DCF";

    /// <summary>
    /// The objects at <paramref name="indexes"/> with their sub-objects as text. Of a DCF or XDC the
    /// configured values come along. Object links do not: they can name objects that were not copied.
    /// </summary>
    /// <param name="source">The document the objects are in; it is not changed.</param>
    /// <param name="indexes">The objects; an index without an object is left out.</param>
    /// <exception cref="DeviceDocumentException">The objects cannot be written.</exception>
    public static string Write(DeviceDocument source, IEnumerable<ushort> indexes)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(indexes);

        DeviceDocument copied = ObjectGroup.Copy(source, indexes, source.FileName, source.Format.IsConfiguration());
        return $"{(copied.Format.IsConfiguration() ? ConfigurationMark : DataSheetMark)}\n{FormatConversion.WriteCanonical(copied)}";
    }

    /// <summary>Reads what <see cref="Write"/> wrote.</summary>
    /// <param name="text">The text from the clipboard.</param>
    /// <returns>A document with the objects, named as the one they were copied from; <see langword="null"/> when the text holds none.</returns>
    public static DeviceDocument? Read(string? text)
    {
        if (text?.IndexOf('\n', StringComparison.Ordinal) is not (> 0 and var end))
        {
            return null;
        }

        DeviceDescriptionFormat format;
        switch (text[..end].TrimEnd('\r'))
        {
            case DataSheetMark:
                format = DeviceDescriptionFormat.Eds;
                break;
            case ConfigurationMark:
                format = DeviceDescriptionFormat.Dcf;
                break;
            default:
                return null;
        }

        try
        {
            DeviceDocument read = FormatConversion.Read(text[(end + 1)..], "objects", format);
            return read.ObjectDictionary.Objects.Count == 0 ? null : Named(read, read.FileInfo.FileName);
        }
        catch (Exception ex) when (ex is EdsParseException or ModelValidationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Checks whether the objects can go into <paramref name="target"/> with the first of them at
    /// <paramref name="first"/> and the others as far from it as they are now.
    /// </summary>
    /// <param name="target">The document they are to be added to.</param>
    /// <param name="objects">The objects, as <see cref="Read"/> returns them.</param>
    /// <param name="first">The index of the first object.</param>
    /// <returns>The first problem and the index it is about, which can be above FFFFh; <see cref="IndexProblem.None"/> when all of them fit.</returns>
    public static (IndexProblem Problem, int Index) Check(DeviceDocument target, DeviceDocument objects, ushort first)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(objects);

        CanOpenObject[] sorted = Sorted(objects);
        int offset = first - sorted[0].Index;
        CanOpenObject[] within = [.. sorted.TakeWhile(o => o.Index + offset <= ushort.MaxValue)];
        (IndexProblem Problem, ushort Index) found = StructureInput.CheckIndexes(target, within.Select(o => ((ushort)(o.Index + offset), o.ObjectType)));
        return found.Problem == IndexProblem.None && within.Length < sorted.Length
            ? (IndexProblem.OutOfRange, sorted[within.Length].Index + offset)
            : found;
    }

    /// <summary>
    /// The next index after that of the first object at which all of them fit into
    /// <paramref name="target"/>; <see langword="null"/> when there is none.
    /// </summary>
    public static ushort? NextFree(DeviceDocument target, DeviceDocument objects)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(objects);

        ushort[] sorted = [.. Sorted(objects).Select(o => o.Index)];
        Dictionary<ushort, CanOpenObject> taken = target.ObjectDictionary.Objects;
        for (int offset = 1; sorted[^1] + offset <= ushort.MaxValue; offset++)
        {
            // The dictionary first: the full check looks into the file.
            ushort first = (ushort)(sorted[0] + offset);
            if (!sorted.Any(i => taken.ContainsKey((ushort)(i + offset))) && Check(target, objects, first).Problem == IndexProblem.None)
            {
                return first;
            }
        }

        return null;
    }

    /// <summary>The same objects with the first of them at <paramref name="first"/> and the others as far from it as before.</summary>
    /// <param name="objects">The objects, as <see cref="Read"/> returns them; the document is not changed.</param>
    /// <param name="first">An index that <see cref="Check"/> accepts.</param>
    public static DeviceDocument MovedTo(DeviceDocument objects, ushort first)
    {
        ArgumentNullException.ThrowIfNull(objects);
        CanOpenObject[] sorted = Sorted(objects);
        int offset = first - sorted[0].Index;
        return ObjectGroup.Of(sorted.Select(o => ObjectCopy.To(o, (ushort)(o.Index + offset))), objects.FileName, objects.Configuration);
    }

    /// <summary>The index of the first of the objects.</summary>
    public static ushort FirstIndex(DeviceDocument objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        return objects.ObjectDictionary.Objects.Keys.Min();
    }

    private static CanOpenObject[] Sorted(DeviceDocument objects) => [.. objects.ObjectDictionary.Objects.Values.OrderBy(o => o.Index)];

    private static DeviceDocument Named(DeviceDocument document, string name)
        => string.IsNullOrWhiteSpace(name) ? document
            : document.Configuration is { } configuration ? DeviceDocument.ForNewConfiguration(name, configuration)
            : DeviceDocument.ForNewDataSheet(name, document.DataSheet!);
}
