using System.Globalization;
using EdsDcfNet;
using EdsDcfNet.Models;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// Renders object dictionary attributes the way CiA 301 / CiA 306 write them. These are protocol
/// terms, not UI text, and are deliberately not localized.
/// </summary>
public static class ObjectDescriptions
{
    /// <summary>The key of the special behaviour flags of an object.</summary>
    public const string ObjFlagsKeyword = "ObjFlags";

    /// <summary>The key of the application-specific name of an object in a DCF.</summary>
    public const string DenotationKeyword = "Denotation";

    /// <summary>The key of the file a DOMAIN object of a DCF is uploaded to.</summary>
    public const string UploadFileKeyword = "UploadFile";

    /// <summary>The key of the file a DOMAIN object of a DCF is downloaded from.</summary>
    public const string DownloadFileKeyword = "DownloadFile";

    /// <summary>The keyword of the parameter reference designator of a DCF, as CiA 306 writes it.</summary>
    public const string ParamRefdKeyword = "ParamRefd";

    /// <summary>The keyword of the permission to map an entry into an SRDO, as CiA 306 writes it.</summary>
    public const string SrdoMappingKeyword = "SRDOMapping";

    /// <summary>The keyword of the object with the inverted data of a safety-relevant one, as CiA 306 writes it.</summary>
    public const string InvertedSradKeyword = "InvertedSRAD";

    /// <summary>The keyword of the links to other objects, as CiA 306 writes it.</summary>
    public const string ObjectLinksKeyword = "ObjectLinks";

    /// <summary>Formats the value of <c>ObjFlags</c> as <c>0x80000001</c>.</summary>
    public static string ObjFlags(uint flags) => string.Create(CultureInfo.InvariantCulture, $"0x{flags:X}");

    /// <summary>Formats an index as <c>0x1018</c>.</summary>
    public static string Index(ushort index) => string.Create(CultureInfo.InvariantCulture, $"0x{index:X4}");

    /// <summary>Formats a sub-index as <c>0x01</c>.</summary>
    public static string SubIndex(byte subIndex) => string.Create(CultureInfo.InvariantCulture, $"0x{subIndex:X2}");

    /// <summary>The CiA 301 name of an object type code, e.g. <c>VAR</c>.</summary>
    public static string ObjectType(byte objectType) => objectType switch
    {
        CanOpenObjectType.Null => "NULL",
        CanOpenObjectType.Domain => "DOMAIN",
        CanOpenObjectType.DefType => "DEFTYPE",
        CanOpenObjectType.DefStruct => "DEFSTRUCT",
        CanOpenObjectType.Var => "VAR",
        CanOpenObjectType.Array => "ARRAY",
        CanOpenObjectType.Record => "RECORD",
        _ => string.Create(CultureInfo.InvariantCulture, $"0x{objectType:X2}"),
    };

    /// <summary>The CiA 301 name of a data type index, e.g. <c>UNSIGNED32</c>.</summary>
    public static string DataType(ushort? dataType) => dataType switch
    {
        null => string.Empty,
        { } value => CanOpenDataType.GetName(value)
            ?? string.Create(CultureInfo.InvariantCulture, $"0x{value:X4}"),
    };

    /// <summary>The CiA 306 keyword of an access type, e.g. <c>rww</c>.</summary>
    public static string Access(AccessType accessType) => accessType switch
    {
        AccessType.ReadOnly => "ro",
        AccessType.WriteOnly => "wo",
        AccessType.ReadWrite => "rw",
        AccessType.ReadWriteInput => "rwr",
        AccessType.ReadWriteOutput => "rww",
        AccessType.Constant => "const",
        _ => accessType.ToString(),
    };
}
