using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>
/// Finds the unit and the decimal prefix that a device profile keeps in objects of their own. An EDS
/// or DCF has no field for them, but it has the values of these objects.
/// </summary>
/// <remarks>
/// The coding is that of CiA 890, which replaces CiA 303-2: the prefix is a power of ten, the unit a
/// code. In one 32-bit object they are prefix, numerator, denominator and a reserved byte, from the
/// highest to the lowest.
/// </remarks>
internal static class ProfileScaling
{
    // From atto to exa.
    private const int LargestPrefix = 18;
    private const int MostDigits = 9;

    private const byte Second = 0x03;
    private const byte SquareSecond = 0x57;
    private const byte LastBaseUnit = 0x07;

    // CiA 890, tables 3 to 6. A code that is reserved there shows as its number.
    private static readonly Dictionary<byte, string> Units = new()
    {
        [0x01] = "m",
        [0x02] = "kg",
        [Second] = "s",
        [0x04] = "A",
        [0x05] = "K",
        [0x06] = "mol",
        [0x07] = "cd",
        [0x10] = "rad",
        [0x11] = "sr",
        [0x20] = "Hz",
        [0x21] = "N",
        [0x22] = "Pa",
        [0x23] = "J",
        [0x24] = "W",
        [0x25] = "C",
        [0x26] = "V",
        [0x27] = "F",
        [0x28] = "Ω",
        [0x29] = "S",
        [0x2A] = "Wb",
        [0x2B] = "T",
        [0x2C] = "H",
        [0x2D] = "°C",
        [0x2E] = "lm",
        [0x2F] = "lx",
        [0x30] = "Bq",
        [0x31] = "Gy",
        [0x32] = "Sv",
        [0x33] = "kat",
        [0x40] = "gon",
        [0x41] = "°",
        [0x42] = "′",
        [0x43] = "″",
        [0x44] = "l",
        [0x45] = "a",
        [0x46] = "ha",
        [0x47] = "min",
        [0x48] = "h",
        [0x49] = "d",
        [0x4A] = "a",
        [0x4B] = "g",
        [0x4C] = "t",
        [0x4E] = "bar",
        [0x4F] = "P",
        [0x50] = "St",
        [0x51] = "eV",
        [0x52] = "u",
        [0x53] = "AU",
        [0x54] = "pc",
        [0x55] = "m/s²",
        [0x56] = "Nm",
        [SquareSecond] = "s²",
        [0x58] = "m²",
        [0x59] = "m³",
        [0x5A] = "Pa·s",
        [0x5B] = "J/(kg·K)",
        [0x5C] = "W/(m·K)",
        [0x5D] = "J/(mol·K)",
        [0x5E] = "W/(m²·sr)",
        [0x5F] = "kat/m³",
    };

    private static readonly Dictionary<(ushort Profile, byte Code), string> ProfileUnits = new()
    {
        // CiA 402-2, table 1.
        [(402, 0xA0)] = "s³",
        [(402, 0xAC)] = "step",
        [(402, 0xB4)] = "rev",
        [(402, 0xB5)] = "inc",

        // CiA 404-1, table 22.
        [(404, 0xA1)] = "at",
        [(404, 0xA2)] = "mmH₂O",
        [(404, 0xA3)] = "mHg",
        [(404, 0xA4)] = "atm",
        [(404, 0xA5)] = "US gal",
        [(404, 0xAB)] = "psi",
        [(404, 0xAC)] = "°F",

        // CiA 408, table 11.
        [(408, 0xA0)] = "m/s",
        [(408, 0xA1)] = "m/min",
        [(408, 0xA2)] = "V/bar",
        [(408, 0xA3)] = "V/m",
        [(408, 0xA4)] = "m/(min·mm)",
        [(408, 0xA5)] = "V/(m/s)",
        [(408, 0xA6)] = "V/(m/s²)",
        [(408, 0xA7)] = "m²",
        [(408, 0xA8)] = "m/s²",
        [(408, 0xA9)] = "l/min",
    };

    // CiA 402-2: the objects whose values are in the user-defined unit of 60A8h to 60ABh.
    private static readonly HashSet<int> Positions =
    [
        0x6062, 0x6064, 0x6065, 0x6067, 0x607A, 0x607B, 0x607C, 0x607D, 0x60B0, 0x60B3, 0x60BA, 0x60BB, 0x60BC, 0x60BD, 0x60E4, 0x60F4,
    ];

    private static readonly HashSet<int> Velocities = [0x606B, 0x606C, 0x606D, 0x606F, 0x607F, 0x6081, 0x6099, 0x60B1, 0x60C8, 0x60C9, 0x60E5, 0x60FF];
    private static readonly HashSet<int> Accelerations = [0x6083, 0x6084, 0x6085, 0x609A, 0x60C5, 0x60C6];

    // CiA 404-1: field value and process value of the inputs, both of the outputs, and the controller,
    // without the digit for the data type. Each group has its unit, and its decimal digits right behind it.
    private static readonly Dictionary<int, HashSet<int>> Measured = new()
    {
        [0x6101] = [0x100, 0x103, 0x120, 0x122],
        [0x6131] = [0x121, 0x123, 0x124, 0x130, 0x133, 0x134, 0x135, 0x136, 0x138, 0x140, 0x143, 0x144, 0x145, 0x146, 0x148, 0x149],
        [0x6301] = [0x300, 0x320, 0x322, 0x342],
        [0x6331] = [0x321, 0x323, 0x324, 0x330, 0x341],
        [0x6406] = [0x400, 0x401, 0x402, 0x403, 0x404, 0x405],
    };

    /// <summary>The scaling of a mapped object; <see langword="null"/> when no profile object states one.</summary>
    /// <param name="document">The document.</param>
    /// <param name="target">The object, which the document has.</param>
    public static PdoScaling? Of(DeviceDocument document, PdoMappingEntry target)
    {
        CanOpenObject found = document.ObjectDictionary.Objects[target.Index];
        ushort profile = DeviceProfiles.GetDeviceProfile(document) ?? 0;
        return OfValueRecord(document, found, target, profile) ?? (target.Index is < 0x6000 or > 0x9FFF ? null : profile switch
        {
            401 => OfAnalogue(document, target),
            402 => OfDrive(document, target),
            404 => OfMeasurement(document, target),
            _ => null,
        });
    }

    // CiA 408: sub-index 1 is the value, 2 the unit, 3 the prefix. Manufacturers do it in their own
    // objects as well; there the names have to say so.
    private static PdoScaling? OfValueRecord(DeviceDocument document, CanOpenObject found, PdoMappingEntry target, ushort profile)
    {
        if (target.SubIndex != 1 || found.SubObjects.GetValueOrDefault((byte)2) is not { DataType: CanOpenDataType.Unsigned8 } unit)
        {
            return null;
        }

        CanOpenSubObject? prefix = found.SubObjects.GetValueOrDefault((byte)3);
        if (!IsRecord(target.Index, unit, prefix, profile))
        {
            return null;
        }

        BigInteger? prefixValue = prefix is null ? 0 : Read(document, target.Index, 3);
        if (prefixValue is not { } power || Read(document, target.Index, 2) is not { } code || code < 0 || code > byte.MaxValue)
        {
            return null;
        }

        string[] sources = prefix is null ? [Address(target.Index, 2)] : [Address(target.Index, 2), Address(target.Index, 3)];
        return Create(power, Name((byte)code, profile), sources);
    }

    private static bool IsRecord(ushort index, CanOpenSubObject unit, CanOpenSubObject? prefix, ushort profile)
    {
        if (prefix is null)
        {
            return IsNamed(unit, "unit");
        }

        if (prefix.DataType != CanOpenDataType.Integer8)
        {
            return false;
        }

        bool isOfProfile = profile == 408 && index is >= 0x6000 and <= 0x9FFF;
        return isOfProfile || (IsNamed(unit, "unit") && IsNamed(prefix, "prefix"));
    }

    // CiA 401: the value as REAL32 is in the unit. The integer beside it is what the converter gives.
    private static PdoScaling? OfAnalogue(DeviceDocument document, PdoMappingEntry target)
        => target.Index switch
        {
            0x6403 => OfCode(document, 0x6430, target.SubIndex, 401),
            0x6413 => OfCode(document, 0x6450, target.SubIndex, 401),
            _ => null,
        };

    // CiA 402: eight axes, each 800h behind the one before.
    private static PdoScaling? OfDrive(DeviceDocument document, PdoMappingEntry target)
    {
        int axis = (target.Index - 0x6000) / 0x800 * 0x800;
        int index = target.Index - axis;
        var position = (ushort)(0x60A8 + axis);
        if (target.SubIndex == 0 && document.ObjectDictionary.Objects[target.Index].SubObjects.Count > 0)
        {
            return null;
        }

        if (Positions.Contains(index))
        {
            return OfCode(document, position, 0, 402);
        }

        // Without a unit of its own a velocity is in position units per second, and an acceleration
        // in velocity units per second.
        bool hasVelocity = document.ObjectDictionary.Objects.ContainsKey((ushort)(position + 1));
        if (Velocities.Contains(index))
        {
            return hasVelocity ? OfCode(document, (ushort)(position + 1), 0, 402) : OfCode(document, position, 0, 402, per: Second);
        }

        if (Accelerations.Contains(index))
        {
            return hasVelocity || document.ObjectDictionary.Objects.ContainsKey((ushort)(position + 2))
                ? OfCode(document, (ushort)(position + 2), 0, 402)
                : OfCode(document, position, 0, 402, per: SquareSecond);
        }

        return index == 0x60A4 ? OfCode(document, (ushort)(position + 3), 0, 402) : null;
    }

    // CiA 404: the first digit of the index is the data type. An integer has decimal digits.
    private static PdoScaling? OfMeasurement(DeviceDocument document, PdoMappingEntry target)
    {
        int unit = Measured.FirstOrDefault(m => m.Value.Contains(target.Index & 0xFFF)).Key;
        if (unit == 0 || target.SubIndex == 0)
        {
            return null;
        }

        if (target.Index < 0x7000)
        {
            return OfCode(document, (ushort)unit, target.SubIndex, 404);
        }

        var digits = (ushort)(unit + 1);
        return Read(document, digits, target.SubIndex) is { } count && count >= 0 && count <= MostDigits
            ? OfCode(document, (ushort)unit, target.SubIndex, 404, digits: ((int)count, Address(digits, target.SubIndex)))
            : null;
    }

    private static PdoScaling? OfCode(DeviceDocument document, ushort index, byte subIndex, ushort profile, byte per = 0, (int Count, string Source)? digits = null)
    {
        if (Read(document, index, subIndex) is not { } number || number < 0 || number > uint.MaxValue)
        {
            return null;
        }

        var code = (uint)number;
        (var numerator, var denominator) = ((byte)(code >> 16), (byte)(code >> 8));

        // CiA 890, clause 5: beside a base unit a denominator of 1 means that there is none.
        if (denominator == 1 && numerator is > 0 and <= LastBaseUnit)
        {
            denominator = 0;
        }

        if (per != 0)
        {
            // "Per second" can only be added to a plain unit.
            if (numerator == 0 || denominator != 0)
            {
                return null;
            }

            denominator = per;
        }

        string unit = Name(numerator, profile);
        if (denominator != 0)
        {
            unit = $"{(unit.Length > 0 ? unit : "1")}/{Name(denominator, profile)}";
        }

        string source = Address(index, subIndex);
        return Create((sbyte)(code >> 24), unit, digits is { } d ? [source, d.Source] : [source], digits?.Count ?? 0);
    }

    private static PdoScaling? Create(BigInteger prefix, string unit, string[] sources, int digits = 0)
        => BigInteger.Abs(prefix) > LargestPrefix || (prefix == digits && unit.Length == 0)
            ? null
            : new PdoScaling(PowerOfTen((int)prefix - digits), unit, string.Join(", ", sources));

    private static decimal PowerOfTen(int exponent)
    {
        decimal power = 1;
        for (int i = 0; i < Math.Abs(exponent); i++)
        {
            power = exponent < 0 ? power / 10 : power * 10;
        }

        return power;
    }

    private static string Name(byte code, ushort profile)
        => code == 0 ? string.Empty
            : ProfileUnits.GetValueOrDefault((profile, code)) ?? Units.GetValueOrDefault(code) ?? string.Create(CultureInfo.InvariantCulture, $"0x{code:X2}");

    private static bool IsNamed(CanOpenSubObject sub, string word) => sub.ParameterName.Contains(word, StringComparison.OrdinalIgnoreCase);

    private static string Address(ushort index, byte subIndex) => string.Create(CultureInfo.InvariantCulture, $"{ObjectDescriptions.Index(index)}:{subIndex:X2}");

    // The value the device starts with, of a sub-object or of an object that has none.
    private static BigInteger? Read(DeviceDocument document, ushort index, byte subIndex)
    {
        if (document.ObjectDictionary.Objects.GetValueOrDefault(index) is not { } found)
        {
            return null;
        }

        ParameterValues values = ParameterValues.Of(document);
        return found.SubObjects.Count > 0
            ? ValueNotation.ReadInteger(values.Raw(found, subIndex), found.SubObjects.GetValueOrDefault(subIndex)?.DataType)
            : subIndex == 0 ? ValueNotation.ReadInteger(values.Raw(found), found.DataType) : null;
    }
}
