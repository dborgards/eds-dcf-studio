using EdsDcfNet.Models;

namespace EdsDcfStudio.Core.Objects;

/// <summary>Copies objects and sub-objects, with everything they say, to another index or sub-index.</summary>
/// <remarks>
/// EdsDcfNet has no public copy. A test compares every public property, so that one a new library
/// version adds cannot be forgotten.
/// </remarks>
public static class ObjectCopy
{
    /// <summary>A deep copy of <paramref name="source"/> and its sub-objects with the given index.</summary>
    public static CanOpenObject To(CanOpenObject source, ushort index)
    {
        ArgumentNullException.ThrowIfNull(source);

        var copy = new CanOpenObject
        {
            Index = index,
            ParameterName = source.ParameterName,
            ObjectType = source.ObjectType,
            DataType = source.DataType,
            AccessType = source.AccessType,
            DefaultValue = source.DefaultValue,
            LowLimit = source.LowLimit,
            HighLimit = source.HighLimit,
            UniqueIdRef = source.UniqueIdRef,
            PdoMappingMode = source.PdoMappingMode,
            ObjFlags = source.ObjFlags,
            SubNumber = source.SubNumber,
            CompactSubObj = source.CompactSubObj,
            ParameterValue = source.ParameterValue,
            Denotation = source.Denotation,
            UploadFile = source.UploadFile,
            DownloadFile = source.DownloadFile,
            InvertedSrad = source.InvertedSrad,
            ParamRefd = source.ParamRefd,
        };

        // Setting SrdoMapping declares it, so only a declared one is copied.
        if (source.SrdoMappingSpecified)
        {
            copy.SrdoMapping = source.SrdoMapping;
        }

        copy.ObjectLinks.AddRange(source.ObjectLinks);
        foreach (KeyValuePair<string, string> entry in source.RemainingEntries)
        {
            copy.RemainingEntries.Add(entry.Key, entry.Value);
        }

        foreach ((byte subIndex, CanOpenSubObject sub) in source.SubObjects)
        {
            copy.SubObjects.Add(subIndex, To(sub, subIndex));
        }

        return copy;
    }

    /// <summary>A copy of <paramref name="source"/> with the given sub-index.</summary>
    public static CanOpenSubObject To(CanOpenSubObject source, byte subIndex)
    {
        ArgumentNullException.ThrowIfNull(source);

        var copy = new CanOpenSubObject
        {
            SubIndex = subIndex,
            ParameterName = source.ParameterName,
            ObjectType = source.ObjectType,
            DataType = source.DataType,
            AccessType = source.AccessType,
            DefaultValue = source.DefaultValue,
            LowLimit = source.LowLimit,
            HighLimit = source.HighLimit,
            ObjFlags = source.ObjFlags,
            UniqueIdRef = source.UniqueIdRef,
            PdoMappingMode = source.PdoMappingMode,
            ParameterValue = source.ParameterValue,
            Denotation = source.Denotation,
            InvertedSrad = source.InvertedSrad,
            ParamRefd = source.ParamRefd,
        };

        if (source.SrdoMappingSpecified)
        {
            copy.SrdoMapping = source.SrdoMapping;
        }

        foreach (KeyValuePair<string, string> entry in source.RemainingEntries)
        {
            copy.RemainingEntries.Add(entry.Key, entry.Value);
        }

        return copy;
    }
}
