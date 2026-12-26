using System.Globalization;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Core.Tests.Mapping;

/// <summary>Unit and prefix out of the objects of a device profile, which an EDS and a DCF have as well.</summary>
public sealed class ProfileScalingTests
{
    private const ushort U8 = CanOpenDataType.Unsigned8;
    private const ushort U32 = CanOpenDataType.Unsigned32;
    private const ushort I8 = CanOpenDataType.Integer8;
    private const ushort I16 = CanOpenDataType.Integer16;
    private const ushort Real = CanOpenDataType.Real32;

    /// <summary>A device of a profile whose TPDO 1 maps one object, with further objects as <c>6381:02</c>, data type and value.</summary>
    private static PdoScaling? Scaling(int profile, string mapped, ushort dataType, params (string Address, ushort DataType, string? Value)[] objects)
        => PdoLayout.ReadAll(Device(profile, mapped, dataType, objects)).Should().ContainSingle().Subject.Signals[0].Scaling;

    private static DeviceDocument Device(int profile, string mapped, ushort dataType, params (string Address, ushort DataType, string? Value)[] objects)
    {
        ElectronicDataSheet sheet = new();
        CanOpenDataType.TryGetBitLength(dataType).Should().NotBeNull();
        Add("1000", U32, profile.ToString(CultureInfo.InvariantCulture));
        Add("1800:01", U32, "0x181");
        Add("1A00:00", U8, "1");
        Add("1A00:01", U32, $"0x{mapped.Replace(":", string.Empty, StringComparison.Ordinal).PadRight(6, '0')}{CanOpenDataType.TryGetBitLength(dataType):X2}");
        Add(mapped, dataType, null);
        foreach ((string address, ushort type, string? value) in objects)
        {
            Add(address, type, value);
        }

        return DeviceDocument.ForNewDataSheet("device.eds", sheet);

        void Add(string address, ushort type, string? value)
        {
            ushort index = ushort.Parse(address.AsSpan(0, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (!sheet.ObjectDictionary.Objects.TryGetValue(index, out CanOpenObject? found))
            {
                sheet.ObjectDictionary.Objects[index] = found = new CanOpenObject { Index = index, ObjectType = 7, ParameterName = "Object", DataType = type, DefaultValue = value };
            }

            if (address.Length > 4)
            {
                byte sub = byte.Parse(address.AsSpan(5), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                string name = sub switch { 2 => "SI unit", 3 => "Prefix", _ => "Value" };
                found.SubObjects[sub] = new CanOpenSubObject { SubIndex = sub, ParameterName = name, DataType = type, DefaultValue = value };
            }
        }
    }

    private static string? Text(PdoScaling? scaling) => scaling is null ? null : $"{PdoScaling.Write(scaling.Multiplier)} {scaling.UnitIn("de")}";

    [Theory]
    [InlineData("0x4E", "0xFD", "0.001 bar")]
    [InlineData("0x4E", "-3", "0.001 bar")]
    [InlineData("0x4E", "0", "1 bar")]
    [InlineData("0xA9", "0xFD", "0.001 l/min")]
    [InlineData("0x01", "0xFA", "0.000001 m")]
    [InlineData("0x01", "3", "1000 m")]
    [InlineData("0x10", "0", "1 rad")]
    [InlineData("0x21", "0", "1 N")]
    [InlineData("0x28", "0", "1 Ω")]
    [InlineData("0x33", "0", "1 kat")]
    [InlineData("0x41", "0", "1 °")]
    [InlineData("0x4C", "0", "1 t")]
    [InlineData("0x4D", "0", "1 0x4D")]
    [InlineData("0x54", "0", "1 pc")]
    [InlineData("0x56", "0", "1 Nm")]
    [InlineData("0x5F", "0", "1 kat/m³")]
    [InlineData("0xC1", "0", "1 0xC1")]
    [InlineData("0", "-1", "0.1 ")]
    [InlineData("0", "0", null)]
    [InlineData("0x4E", "19", null)]
    [InlineData("0x4E", "", null)]
    [InlineData("", "0", null)]
    [InlineData("-1", "0", null)]
    [InlineData("0x100", "0", null)]
    public void CiA_408_has_unit_and_prefix_behind_the_value(string unit, string prefix, string? expected)
    {
        PdoScaling? scaling = Scaling(408, "6381:01", I16, ("6381:02", U8, unit), ("6381:03", I8, prefix));

        Text(scaling).Should().Be(expected);
        (scaling?.Source).Should().Be(expected is null ? null : "0x6381:02, 0x6381:03");
    }

    [Fact]
    public void A_configured_unit_counts_in_a_DCF()
    {
        DeviceDocument eds = Device(408, "6381:01", I16, ("6381:02", U8, "0x4E"), ("6381:03", I8, "0"));
        DeviceConfigurationFile configuration = new();
        foreach ((ushort index, CanOpenObject found) in eds.ObjectDictionary.Objects)
        {
            configuration.ObjectDictionary.Objects[index] = found;
        }

        configuration.ObjectDictionary.Objects[0x6381].SubObjects[3].ParameterValue = "-3";

        Text(PdoLayout.ReadAll(DeviceDocument.ForNewConfiguration("node.dcf", configuration))[0].Signals[0].Scaling).Should().Be("0.001 bar");
        Text(PdoLayout.ReadAll(eds)[0].Signals[0].Scaling).Should().Be("1 bar", "an EDS has the default");
    }

    [Fact]
    public void Elsewhere_the_names_say_that_an_object_has_unit_and_prefix()
    {
        (string, ushort, string?)[] record = [("2000:02", U8, "0x4E"), ("2000:03", I8, "-1")];
        Text(Scaling(0, "2000:01", I16, record)).Should().Be("0.1 bar");
        Text(Scaling(408, "2000:01", I16, record)).Should().Be("0.1 bar");
        Text(Scaling(0, "2000:01", I16, record[0])).Should().Be("1 bar");
        Scaling(0, "2000:01", I16, record[0], ("2000:03", U8, "1")).Should().BeNull("a prefix has a sign");
        Scaling(0, "2000:01", I16, ("2000:02", I16, "0x4E")).Should().BeNull();
        Scaling(0, "2000:04", I16, record).Should().BeNull("the unit is that of the value");

        foreach ((int profile, string address, int sub) in new[] { (0, "2000:01", 2), (0, "2000:01", 3), (408, "2000:01", 2), (408, "A000:01", 2) })
        {
            DeviceDocument unnamed = Device(profile, address, I16, (address[..5] + "02", U8, "0x4E"), (address[..5] + "03", I8, "-1"));
            unnamed.ObjectDictionary.Objects[Convert.ToUInt16(address[..4], 16)].SubObjects[(byte)sub].ParameterName = "Something";
            PdoLayout.ReadAll(unnamed)[0].Signals[0].Scaling.Should().BeNull();
        }

        DeviceDocument profiled = Device(408, "6381:01", I16, ("6381:02", U8, "0x4E"), ("6381:03", I8, "-1"));
        profiled.ObjectDictionary.Objects[0x6381].SubObjects[2].ParameterName = "Einheit";
        Text(PdoLayout.ReadAll(profiled)[0].Signals[0].Scaling).Should().Be("0.1 bar");
        profiled.ObjectDictionary.Objects[0x6381].SubObjects.Remove(3);
        PdoLayout.ReadAll(profiled)[0].Signals[0].Scaling.Should().BeNull();
    }

    [Theory]
    [InlineData("7130:01", I16, "0x004E0000", "2", "0.01 bar")]
    [InlineData("9130:01", CanOpenDataType.Integer32, "0xFD4E0000", "1", "0.0001 bar")]
    [InlineData("7140:01", I16, "0x00AC0000", "1", "0.1 °F")]
    [InlineData("7130:01", I16, "0", "2", "0.01 ")]
    [InlineData("7130:01", I16, "0x00010300", "0", "1 m/s")]
    [InlineData("7130:01", I16, "0x00000300", "0", "1 1/s")]
    [InlineData("7130:01", I16, "0x00010100", "0", "1 m")]
    [InlineData("7130:01", I16, "0x00070100", "0", "1 cd")]
    [InlineData("7130:01", I16, "0x00000100", "0", "1 1/m")]
    [InlineData("7130:01", I16, "0x00210100", "0", "1 N/m")]
    [InlineData("7130:01", I16, "0x004E0000", null, null)]
    [InlineData("7130:01", I16, "0x004E0000", "10", null)]
    [InlineData("7130:01", I16, "0x004E0000", "-1", null)]
    [InlineData("7130:01", I16, null, "1", null)]
    [InlineData("7130:01", I16, "-1", "1", null)]
    [InlineData("7130:01", I16, "0x1FFFFFFFF", "1", null)]
    [InlineData("6130:01", Real, "0xFD4E0000", "2", "0.001 bar")]
    [InlineData("7150:01", I16, "0x004E0000", "2", null)]
    [InlineData("7130:00", I16, "0x004E0000", "2", null)]
    [InlineData("2130:01", I16, "0x004E0000", "2", null)]
    public void CiA_404_has_a_unit_and_decimal_digits_for_every_channel(string mapped, ushort dataType, string? unit, string? digits, string? expected)
        => Text(Scaling(404, mapped, dataType, ("6131:01", U32, unit), ("6132:01", U8, digits))).Should().Be(expected);

    [Fact]
    public void Another_channel_and_the_field_value_have_a_unit_of_their_own()
    {
        (string, ushort, string?)[] units = [("6131:01", U32, "0x004E0000"), ("6132:01", U8, "2"), ("6101:01", U32, "0x00040000"), ("6102:01", U8, "3")];

        Text(Scaling(404, "7100:01", I16, units)).Should().Be("0.001 A");
        Scaling(404, "7130:02", I16, units).Should().BeNull();
        Scaling(404, "7300:01", I16, units).Should().BeNull();
        Scaling(404, "7130:01", I16, ("6131", U32, "0x004E0000"), ("6132", U8, "2")).Should().BeNull("a channel is a sub-index");
    }

    [Theory]
    [InlineData("6064", "0.001 m")]
    [InlineData("606C", "0.001 m/s")]
    [InlineData("6083", "0.001 m/s²")]
    [InlineData("60A4", null)]
    [InlineData("6041", null)]
    [InlineData("6864", null)]
    public void CiA_402_derives_the_velocity_from_the_unit_of_the_position(string mapped, string? expected)
        => Text(Scaling(402, mapped, CanOpenDataType.Integer32, ("60A8", U32, "0xFD010000"))).Should().Be(expected);

    [Theory]
    [InlineData("606C", "0.1 rev/min")]
    [InlineData("6083", null)]
    [InlineData("60A4", "1 rev/s³")]
    [InlineData("6864", "1 inc")]
    [InlineData("686C", "1 inc/s")]
    [InlineData("607D:01", "0.001 m")]
    [InlineData("607D:00", null)]
    public void A_drive_can_state_every_unit_and_every_axis_its_own(string mapped, string? expected)
        => Text(Scaling(
            402, mapped, CanOpenDataType.Integer32,
            ("60A8", U32, "0xFD010000"), ("60A9", U32, "0xFFB44700"), ("60AB", U32, "0x00B4A000"), ("68A8", U32, "0x00B50000"))).Should().Be(expected);

    [Fact]
    public void An_acceleration_can_have_a_unit_of_its_own_and_per_second_needs_a_plain_unit()
    {
        Text(Scaling(402, "6083", U32, ("60AA", U32, "0x00550000"))).Should().Be("1 m/s²");
        Scaling(402, "606C", U32, ("60A8", U32, "0x00010300")).Should().BeNull();
        Text(Scaling(402, "606C", U32, ("60A8", U32, "0xFD010100"))).Should().Be("0.001 m/s");
        Scaling(402, "606C", U32, ("60A8", U32, "0")).Should().BeNull();
        Scaling(402, "606C", U32, ("60A8:01", U32, "0x00010000")).Should().BeNull("the unit is no record");
    }

    [Theory]
    [InlineData("6403:01", Real, "0.001 V")]
    [InlineData("6413:01", Real, "1 A")]
    [InlineData("6401:01", I16, null)]
    public void CiA_401_states_the_unit_of_the_values_that_are_REAL(string mapped, ushort dataType, string? expected)
        => Text(Scaling(401, mapped, dataType, ("6430:01", U32, "0xFD260000"), ("6450:01", U32, "0x00040000"))).Should().Be(expected);

    [Fact]
    public void Without_a_profile_or_the_object_nothing_is_known()
    {
        Scaling(406, "6004", U32).Should().BeNull();
        DeviceDocument missing = Device(408, "6381:01", I16, ("6381:02", U8, "0x4E"), ("6381:03", I8, "0"));
        missing.ObjectDictionary.Objects.Remove(0x6381);
        PdoLayout.ReadAll(missing)[0].Signals[0].Scaling.Should().BeNull();
    }

    [Fact]
    public void What_the_parameter_of_an_XDD_states_goes_first()
    {
        static PdoScaling? With(ApParameter parameter)
        {
            DeviceDocument document = Device(408, "6381:01", I16, ("6381:02", U8, "0x4E"), ("6381:03", I8, "0"));
            parameter.UniqueId = "P";
            document.DataSheet!.ApplicationProcess = new ApplicationProcess();
            document.DataSheet.ApplicationProcess.ParameterList.Add(parameter);
            document.ObjectDictionary.Objects[0x6381].SubObjects[1].UniqueIdRef = "P";
            return PdoLayout.ReadAll(document)[0].Signals[0].Scaling;
        }

        Text(With(new ApParameter())).Should().Be("1 bar");
        With(new ApParameter { Multiplier = "2" })!.Multiplier.Should().Be(2);
        With(new ApParameter { Offset = "2" })!.Offset.Should().Be(2);
        With(new ApParameter { Unit = new ApUnit() })!.Source.Should().BeNull();
    }

    [Fact]
    public void A_new_prefix_or_unit_is_a_counterexample_and_the_same_unit_in_an_XDD_is_not()
    {
        static PdoLayout Valve(string unit, string prefix) => PdoLayout.ReadAll(Device(408, "6381:01", I16, ("6381:02", U8, unit), ("6381:03", I8, prefix)))[0];
        PdoLayout Xdd(string? label, string? multiplier = "0.001")
        {
            DeviceDocument document = Device(0, "6381:01", I16);
            ApParameter parameter = new() { UniqueId = "P", Multiplier = multiplier };
            if (label is not null)
            {
                parameter.Unit = new ApUnit();
                parameter.Unit.LabelGroup.Labels.Add(new ApLabel { Lang = "de", Text = label });
            }

            document.DataSheet!.ApplicationProcess = new ApplicationProcess();
            document.DataSheet.ApplicationProcess.ParameterList.Add(parameter);
            document.ObjectDictionary.Objects[0x6381].SubObjects[1].UniqueIdRef = "P";
            return PdoLayout.ReadAll(document)[0];
        }

        static bool Differ(PdoLayout left, PdoLayout right) => new PdoLayoutComparison(left, right).FindCounterexample() is not null;

        PdoLayout valve = Valve("0x4E", "-3");
        Differ(valve, Valve("0x4E", "0xFD")).Should().BeFalse();
        Differ(valve, Valve("0x4E", "0")).Should().BeTrue();
        Differ(valve, Valve("0xA9", "-3")).Should().BeTrue();
        Differ(valve, Xdd("bar")).Should().BeFalse();
        Differ(Xdd("psi"), valve).Should().BeTrue();
        Differ(valve, Xdd(null)).Should().BeFalse();
        Differ(valve, Xdd(null, null)).Should().BeFalse("the parameter states nothing");
        Differ(Xdd(null, null), valve).Should().BeFalse();
        Differ(Xdd(null, null), Xdd(null)).Should().BeTrue("without a multiplier it is 1 in CiA 311");
        Differ(valve, Xdd("bar", null)).Should().BeTrue();
        Differ(valve, Valve("0", "-3")).Should().BeFalse("one of them names no unit");
        Differ(Valve("0", "-3"), valve).Should().BeFalse();
        Differ(Valve("0", "-3"), Valve("0", "-3")).Should().BeFalse();
        Differ(Valve("0", "-3"), Xdd("bar")).Should().BeFalse();
    }
}
