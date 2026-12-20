namespace EdsDcfStudio.Core.Objects;

/// <summary>The index ranges CiA 301 divides the object dictionary into.</summary>
public enum ObjectArea
{
    /// <summary>0x0001–0x0FFF: data type definitions.</summary>
    DataTypes,

    /// <summary>0x1000–0x1FFF: communication profile area.</summary>
    Communication,

    /// <summary>0x2000–0x5FFF: manufacturer-specific profile area.</summary>
    Manufacturer,

    /// <summary>0x6000–0x9FFF: standardized profile area.</summary>
    DeviceProfile,

    /// <summary>0xA000–0xFFFF: network variables, system variables and reserved indices.</summary>
    Other,
}

/// <summary>Classifies object indices.</summary>
public static class ObjectAreas
{
    /// <summary>Returns the area <paramref name="index"/> belongs to.</summary>
    public static ObjectArea Of(ushort index) => index switch
    {
        < 0x1000 => ObjectArea.DataTypes,
        < 0x2000 => ObjectArea.Communication,
        < 0x6000 => ObjectArea.Manufacturer,
        < 0xA000 => ObjectArea.DeviceProfile,
        _ => ObjectArea.Other,
    };
}
