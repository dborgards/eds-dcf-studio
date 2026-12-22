using System.Globalization;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Mapping;

public sealed class PdoMappingTests
{
    private static readonly string SamplePath = Path.Join(AppContext.BaseDirectory, "TestData", "pdo-drive.eds");

    private static DeviceDocument Sample() => DeviceDocument.ForNewDataSheet("pdo-drive.eds", CanOpenFile.Eds.ReadFile(SamplePath));

    private static Pdo Pdo(DeviceDocument document, PdoDirection direction, int number)
        => PdoReader.Read(document).Single(p => p.Direction == direction && p.Number == number);

    private static string?[] Defaults(DeviceDocument document, ushort index)
        => [.. document.ObjectDictionary.Objects[index].SubObjects.OrderBy(s => s.Key).Select(s => s.Value.DefaultValue)];

    private static CanOpenObject Mapping(ushort index, params string?[] values)
    {
        CanOpenObject mapping = new() { Index = index, ObjectType = CanOpenObjectType.Record, ParameterName = "Mapping" };
        for (byte i = 0; i < values.Length; i++)
        {
            mapping.SubObjects[i] = new CanOpenSubObject { SubIndex = i, ParameterName = "Entry", AccessType = AccessType.ReadWrite, DefaultValue = values[i] };
        }

        return mapping;
    }

    private static CanOpenObject Variable(ushort index, AccessType access = AccessType.ReadWrite, ushort dataType = CanOpenDataType.Unsigned8, PdoMappingMode mode = PdoMappingMode.Optional)
        => new() { Index = index, ObjectType = CanOpenObjectType.Var, ParameterName = "Value", DataType = dataType, AccessType = access, PdoMappingMode = mode };

    private static DeviceDocument Eds(params CanOpenObject[] objects)
    {
        ElectronicDataSheet sheet = new();
        foreach (CanOpenObject item in objects)
        {
            sheet.ObjectDictionary.Objects[item.Index] = item;
        }

        return DeviceDocument.ForNewDataSheet("device.eds", sheet);
    }

    private static DeviceDocument Dcf(params CanOpenObject[] objects)
    {
        DeviceConfigurationFile configuration = new();
        configuration.DeviceCommissioning.NodeId = 5;
        foreach (CanOpenObject item in objects)
        {
            configuration.ObjectDictionary.Objects[item.Index] = item;
        }

        return DeviceDocument.ForNewConfiguration("node.dcf", configuration);
    }

    [Fact]
    public void An_object_goes_behind_the_others()
    {
        DeviceDocument document = Eds(Mapping(0x1600, "1", "0x20000008", "0", "0"), Variable(0x2000), Variable(0x2001, dataType: CanOpenDataType.Unsigned16));

        PdoMappingChange change = PdoMapping.Add(document, Pdo(document, PdoDirection.Receive, 1), 0x2001, 0);
        change.Apply();

        Defaults(document, 0x1600).Should().Equal("2", "0x20000008", "0x20010010", "0");
        (change.MappingIndex, change.SubIndex).Should().Be(((ushort)0x1600, (byte)2));
        change.Changed.Should().Equal(2, 0);

        change.Revert();
        Defaults(document, 0x1600).Should().Equal("1", "0x20000008", "0", "0");
    }

    [Fact]
    public void An_object_goes_before_an_entry_and_the_others_keep_their_notation()
    {
        DeviceDocument document = Eds(Mapping(0x1600, "0x02", "536870920", "0x20010008", "0"), Variable(0x2000), Variable(0x2001), Variable(0x2002));

        PdoMapping.Add(document, Pdo(document, PdoDirection.Receive, 1), 0x2002, 0, before: 1).Apply();

        Defaults(document, 0x1600).Should().Equal("0x03", "0x20020008", "536870920", "0x20010008");
    }

    [Fact]
    public void A_removed_entry_leaves_no_gap()
    {
        DeviceDocument document = Eds(Mapping(0x1A00, "3", "0x20000008", "0x20010008", "0x20020008", "0x20030008"));
        PdoMappingChange change = PdoMapping.Remove(document, Pdo(document, PdoDirection.Transmit, 1), 1);

        change.Apply();
        Defaults(document, 0x1A00).Should().Equal(["2", "0x20010008", "0x20020008", "0", "0x20030008"], "what sub-index 0 does not count stays");

        change.Revert();
        Defaults(document, 0x1A00).Should().Equal("3", "0x20000008", "0x20010008", "0x20020008", "0x20030008");
    }

    [Theory]
    [InlineData(1, 3, 3, "B", "C", "A")]
    [InlineData(1, 4, 3, "B", "C", "A")]
    [InlineData(3, 1, 1, "C", "A", "B")]
    [InlineData(2, 2, 2, "A", "B", "C")]
    public void An_entry_moves_to_another_place(byte from, byte to, byte at, params string[] order)
    {
        Dictionary<string, string> value = new() { ["A"] = "0x20000008", ["B"] = "0x20010008", ["C"] = "0x20020008" };
        DeviceDocument document = Eds(Mapping(0x1600, ["3", .. value.Values]));

        PdoMappingChange change = PdoMapping.Move(document, Pdo(document, PdoDirection.Receive, 1), from, to);
        change.Apply();

        Defaults(document, 0x1600).Should().Equal(["3", .. order.Select(o => value[o])]);
        change.SubIndex.Should().Be(at);
        change.Changed.Any().Should().Be(from != to);
    }

    [Fact]
    public void The_first_object_switches_a_mapping_on_and_the_last_one_off()
    {
        DeviceDocument document = Eds(Mapping(0x1600, "0", "0x20010008"), Variable(0x2000));

        PdoMapping.Add(document, Pdo(document, PdoDirection.Receive, 1), 0x2000, 0).Apply();
        Defaults(document, 0x1600).Should().Equal("1", "0x20000008");

        PdoMapping.Remove(document, Pdo(document, PdoDirection.Receive, 1), 1).Apply();
        Defaults(document, 0x1600).Should().Equal("0", "0");
    }

    [Fact]
    public void A_configuration_gets_configured_values()
    {
        DeviceDocument document = Dcf(Mapping(0x1600, "1", "0x20000008", "0"), Variable(0x2000), Variable(0x2001));
        PdoMappingChange change = PdoMapping.Add(document, Pdo(document, PdoDirection.Receive, 1), 0x2001, 0);

        change.Apply();

        Defaults(document, 0x1600).Should().Equal("1", "0x20000008", "0");
        document.ObjectDictionary.Objects[0x1600].SubObjects.OrderBy(s => s.Key).Select(s => s.Value.ParameterValue)
            .Should().Equal(["2", null, "0x20010008"], "the entry that stays needs no configured value");

        change.Revert();
        document.ObjectDictionary.Objects[0x1600].SubObjects.Values.Should().OnlyContain(s => s.ParameterValue == null);
    }

    [Fact]
    public void A_mapping_the_device_does_not_let_write_is_fixed_in_a_configuration_only()
    {
        CanOpenObject mapping = Mapping(0x1600, "1", "0x20000008", "0");
        mapping.SubObjects[0].AccessType = AccessType.Constant;

        DeviceDocument configuration = Dcf(mapping), type = Eds(mapping);

        PdoMapping.WhyFixed(configuration, Pdo(configuration, PdoDirection.Receive, 1)).Should().Be(PdoMappingRefusal.Fixed);
        PdoMapping.WhyFixed(type, Pdo(type, PdoDirection.Receive, 1)).Should().Be(PdoMappingRefusal.None);
    }

    [Fact]
    public void Mappings_that_cannot_be_changed_say_why()
    {
        CanOpenObject compact = Mapping(0x1603, "1", "0x20000008");
        compact.CompactSubObj = 1;
        CanOpenObject gap = Mapping(0x1604, "3", "0x20000008", "0", "0x20000008");
        gap.SubObjects.Remove(2);
        DeviceDocument document = Eds(new CanOpenObject { Index = 0x1400 }, Mapping(0x1601, "254", "0"), Mapping(0x1602, [null]), compact, gap);

        PdoReader.Read(document).Select(p => PdoMapping.WhyFixed(document, p)).Should().Equal(
            PdoMappingRefusal.NoMapping, PdoMappingRefusal.Multiplexed, PdoMappingRefusal.NoMapping, PdoMappingRefusal.Compact, PdoMappingRefusal.NoMapping);
    }

    [Fact]
    public void An_expanded_mapping_parameter_is_not_fixed_for_being_compact()
    {
        CanOpenObject compact = Mapping(0x1600, "1", "0x20000008");
        compact.CompactSubObj = 1;
        foreach (CanOpenSubObject sub in compact.SubObjects.Values)
        {
            sub.DataType = CanOpenDataType.Unsigned32;
        }

        DeviceDocument document = Eds(new CanOpenObject { Index = 0x1400 }, compact);
        PdoMapping.WhyFixed(document, Pdo(document, PdoDirection.Receive, 1)).Should().Be(PdoMappingRefusal.Compact);

        ObjectStructure.ExpandCompactObject(document, 0x1600).Apply();

        PdoMapping.WhyFixed(document, Pdo(document, PdoDirection.Receive, 1)).Should().Be(PdoMappingRefusal.None);
    }

    [Fact]
    public void Objects_that_do_not_go_into_the_PDO_say_why()
    {
        DeviceDocument document = Eds(
            Mapping(0x1600, "2", "0x20000020", "0x20000010", "0"),
            Mapping(0x1601, "1", "0x20000008"),
            Variable(0x2000),
            Variable(0x2001, mode: PdoMappingMode.No),
            Variable(0x2002, AccessType.ReadOnly),
            Variable(0x2003, dataType: CanOpenDataType.VisibleString),
            Variable(0x2004, dataType: CanOpenDataType.Unsigned32),
            Variable(0x2005, mode: PdoMappingMode.Tpdo),
            Mapping(0x2006, "1", "0"));
        Pdo first = Pdo(document, PdoDirection.Receive, 1), full = Pdo(document, PdoDirection.Receive, 2);

        PdoMapping.WhyNot(document, first, 0x2000, 0).Should().Be(PdoMappingRefusal.None);
        PdoMapping.WhyNot(document, first, 0x2000, 1).Should().Be(PdoMappingRefusal.NotMappable);
        PdoMapping.WhyNot(document, first, 0x2001, 0).Should().Be(PdoMappingRefusal.NotMappable);
        PdoMapping.WhyNot(document, first, 0x2002, 0).Should().Be(PdoMappingRefusal.WrongDirection);
        PdoMapping.WhyNot(document, first, 0x2003, 0).Should().Be(PdoMappingRefusal.NoFixedLength);
        PdoMapping.WhyNot(document, first, 0x2004, 0).Should().Be(PdoMappingRefusal.NoRoom);
        PdoMapping.WhyNot(document, first, 0x2005, 0).Should().Be(PdoMappingRefusal.WrongDirection);
        PdoMapping.WhyNot(document, first, 0x3000, 0).Should().Be(PdoMappingRefusal.NotMappable);
        PdoMapping.WhyNot(document, full, 0x2000, 0).Should().Be(PdoMappingRefusal.NoEntryLeft);
        FluentActions.Invoking(() => PdoMapping.Add(document, full, 0x2000, 0)).Should().Throw<InvalidOperationException>();

        PdoMapping.IsMappable(document, 0x2002, 0, PdoDirection.Transmit).Should().BeTrue();
        PdoMapping.IsMappable(document, 0x2002, 0, PdoDirection.Receive).Should().BeFalse("it is read-only");
        PdoMapping.IsMappable(document, 0x2003, 0, PdoDirection.Receive).Should().BeFalse();
        PdoMapping.IsMappable(document, 0x2006, 1, PdoDirection.Receive).Should().BeFalse();
    }

    [Fact]
    public void A_save_changes_the_lines_of_the_mapping_only()
    {
        string text = File.ReadAllText(SamplePath);
        ElectronicDataSheet sheet = CanOpenFile.Eds.ReadString(text);
        DeviceDocument document = DeviceDocument.ForNewDataSheet("pdo-drive.eds", sheet);
        PdoMapping.Remove(document, Pdo(document, PdoDirection.Transmit, 1), 3).Apply();

        string saved = CanOpenFile.Eds.UpdateString(text, sheet);

        string[] before = text.Split('\n'), after = saved.Split('\n');
        after.Should().HaveSameCount(before);
        before.Zip(after).Where(l => l.First != l.Second).Select(l => l.Second.Trim()).Should().Equal("DefaultValue=2", "DefaultValue=0");
        Pdo(DeviceDocument.ForNewDataSheet("pdo-drive.eds", CanOpenFile.Eds.ReadString(saved)), PdoDirection.Transmit, 1).UsedBits.Should().Be(48);
    }

    public static TheoryData<AccessType, PdoDirection> Accesses()
    {
        TheoryData<AccessType, PdoDirection> data = [];
        foreach (AccessType access in Enum.GetValues<AccessType>())
        {
            data.Add(access, PdoDirection.Receive);
            data.Add(access, PdoDirection.Transmit);
        }

        return data;
    }

    // The rules are the ones of the validation: what it reports is not offered, and the other way round.
    [Theory]
    [MemberData(nameof(Accesses))]
    public void Access_and_direction_agree_with_the_validation(AccessType access, PdoDirection direction)
    {
        DeviceDocument document = Sample();
        CanOpenObject lamp = document.ObjectDictionary.Objects[0x2000];
        (lamp.AccessType, lamp.PdoMapping) = (access, true);
        ushort index = (ushort)(direction == PdoDirection.Receive ? 0x1600 : 0x1A00);
        CanOpenObject mapping = document.ObjectDictionary.Objects[index];
        mapping.SubObjects[0].DefaultValue = "1";
        mapping.SubObjects[1].DefaultValue = "0x20000001";

        bool reported = CanOpenIniValidator.ValidateString(CanOpenFile.Eds.WriteToString(document.DataSheet!), CanOpenIniFormat.Eds, "drive.eds", new CanOpenIniValidationOptions(), TestContext.Current.CancellationToken)
            .Any(i => i.Code == "PDO002" && i.Section?.StartsWith(index.ToString("X4", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase) == true);

        PdoMapping.WhyNot(document, Pdo(document, direction, 1), 0x2000, 0)
            .Should().Be(reported ? PdoMappingRefusal.WrongDirection : PdoMappingRefusal.None);
    }
}
