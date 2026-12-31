using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Mapping;

public sealed class SrdoMappingTests
{
    [Fact]
    public void An_object_is_added_to_a_device_type_with_its_inverted_counterpart()
    {
        DeviceDocument document = SafetyDevice.Eds();
        PdoMappingChange change = SrdoMapping.Add(document, document.Srdo(2), 0x6120, 0);
        change.Apply();

        document.Defaults(0x1382).Should().Equal("4", "0x61260110", "0x61270110", "0x61200010", "0x61210010");
        document.Sub(0x1382, 4).Should().Match<CanOpenSubObject>(s => s.DataType == CanOpenDataType.Unsigned32 && s.AccessType == AccessType.ReadWrite);
        document.Srdo(2).Pairs.Should().HaveCount(2);

        change.Revert();
        document.Defaults(0x1382).Should().Equal("2", "0x61260110", "0x61270110");
    }

    [Fact]
    public void An_empty_mapping_takes_the_first_pair()
    {
        DeviceDocument document = SafetyDevice.Eds();
        SrdoMapping.Remove(document, document.Srdo(2), 1).Apply();
        document.Defaults(0x1382).Should().Equal("0");

        SrdoMapping.Add(document, document.Srdo(2), 0x6126, 1).Apply();

        document.Defaults(0x1382).Should().Equal("2", "0x61260110", "0x61270110");
    }

    [Fact]
    public void A_configuration_keeps_its_entries_when_a_pair_is_taken_out_and_uses_them_again()
    {
        DeviceDocument document = SafetyDevice.Dcf();
        PdoMappingChange remove = SrdoMapping.Remove(document, document.Srdo(1), 1);
        remove.Apply();

        string?[] Values() => [.. document.Object(0x1381).SubObjects.OrderBy(s => s.Key).Select(s => s.Value.ParameterValue)];
        document.Srdo(1).Pairs.Single().Plain!.Raw.Should().Be("0x61300008");
        document.Object(0x1381).SubObjects.Should().HaveCount(5);
        document.Srdo(1).Entries.Skip(2).Should().OnlyContain(e => !e.IsActive);

        SrdoMapping.Add(document, document.Srdo(1), 0x6120, 0).Apply();
        Values().Should().Equal("4", "0x61300008", "0x61310008", "0x61200010", "0x61210010");
    }

    [Fact]
    public void A_pair_in_front_leaves_a_device_type_with_both_entries()
    {
        DeviceDocument document = SafetyDevice.Eds();
        PdoMappingChange change = SrdoMapping.Remove(document, document.Srdo(1), 1);
        change.Apply();

        document.Defaults(0x1381).Should().Equal("2", "0x61300008", "0x61310008");
        change.Revert();
        document.Defaults(0x1381).Should().Equal("4", "0x61200010", "0x61210010", "0x61300008", "0x61310008");
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public void A_pair_moves_as_a_whole(int pair, int to)
    {
        DeviceDocument document = SafetyDevice.Eds();
        PdoMappingChange change = SrdoMapping.Move(document, document.Srdo(1), pair, to);
        change.Apply();

        document.Defaults(0x1381).Should().Equal("4", "0x61300008", "0x61310008", "0x61200010", "0x61210010");
        change.SubIndex.Should().Be((byte)((2 * to) - 1));
        change.Revert();
        document.Defaults(0x1381).Should().Equal("4", "0x61200010", "0x61210010", "0x61300008", "0x61310008");
    }

    [Fact]
    public void A_configuration_moves_the_configured_values()
    {
        DeviceDocument document = SafetyDevice.Dcf();
        string?[] defaults = [.. document.Defaults(0x1381)];
        SrdoMapping.Move(document, document.Srdo(1), 1, 2).Apply();

        document.Srdo(1).Pairs.Select(p => p.Plain!.Raw).Should().Equal("0x61300008", "0x61200010");
        document.Defaults(0x1381).Should().Equal(defaults);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 1)]
    [InlineData(1, 0)]
    [InlineData(1, 3)]
    public void A_pair_moves_only_among_the_others(int pair, int to)
    {
        DeviceDocument document = SafetyDevice.Eds();
        FluentActions.Invoking(() => SrdoMapping.Move(document, document.Srdo(1), pair, to)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_pair_of_a_fixed_mapping_does_not_move()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Object(0x1381).CompactSubObj = 4;
        FluentActions.Invoking(() => SrdoMapping.Move(document, document.Srdo(1), 1, 2)).Should().Throw<InvalidOperationException>();
    }

    public static TheoryData<SrdoMappingRefusal, ushort, byte, Action<DeviceDocument>> Refusals => new()
    {
        { SrdoMappingRefusal.NotMappable, 0x7000, 0, _ => { } },
        { SrdoMappingRefusal.NotMappable, 0x6120, 0, d => d.Object(0x6120).SrdoMapping = false },
        { SrdoMappingRefusal.NotMappable, 0x6126, 1, d => d.Sub(0x6126, 1).SrdoMapping = false },
        { SrdoMappingRefusal.NotMappable, 0x6120, 0, d => d.Object(0x6120).DataType = CanOpenDataType.VisibleString },
        { SrdoMappingRefusal.NoInverted, 0x6121, 0, _ => { } },
        { SrdoMappingRefusal.NoInverted, 0x6120, 0, d => d.Object(0x6120).InvertedSrad = "0x700000" },
        { SrdoMappingRefusal.NoInverted, 0x6120, 0, d => d.Object(0x6121).DataType = CanOpenDataType.Unsigned8 },
        { SrdoMappingRefusal.WrongDirection, 0x6120, 0, d => d.Sub(0x1301, 1).DefaultValue = "2" },
        { SrdoMappingRefusal.WrongDirection, 0x6120, 0, d => d.Object(0x6121).AccessType = AccessType.WriteOnly },
        { SrdoMappingRefusal.NoRoom, 0x6120, 0, d => (d.Object(0x6120).DataType, d.Object(0x6121).DataType) = (CanOpenDataType.Unsigned64, CanOpenDataType.Unsigned64) },
        { SrdoMappingRefusal.NoMapping, 0x6120, 0, d => d.ObjectDictionary.Objects.Remove(0x1381) },
        { SrdoMappingRefusal.NoMapping, 0x6120, 0, d => d.Sub(0x1381, 0).DefaultValue = "3" },
        { SrdoMappingRefusal.NoMapping, 0x6120, 0, d => d.Sub(0x1381, 0).DefaultValue = null },
        { SrdoMappingRefusal.NoMapping, 0x6120, 0, d => d.Object(0x1381).SubObjects.Remove(3) },
        { SrdoMappingRefusal.Compact, 0x6120, 0, d => d.Object(0x1381).CompactSubObj = 4 },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void What_does_not_fit_is_refused(SrdoMappingRefusal expected, ushort index, byte subIndex, Action<DeviceDocument> prepare)
    {
        DeviceDocument document = SafetyDevice.Eds();
        prepare(document);
        Srdo srdo = document.Srdo(1);

        SrdoMapping.WhyNot(document, srdo, index, subIndex).Should().Be(expected);
        FluentActions.Invoking(() => SrdoMapping.Add(document, srdo, index, subIndex)).Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)1)]
    public void A_configuration_cannot_change_what_the_device_fixes(byte subIndex)
    {
        DeviceDocument document = SafetyDevice.Dcf();
        document.Sub(0x1381, subIndex).AccessType = AccessType.ReadOnly;
        Srdo srdo = document.Srdo(1);

        SrdoMapping.WhyFixed(document, srdo).Should().Be(SrdoMappingRefusal.Fixed);
        FluentActions.Invoking(() => SrdoMapping.Remove(document, srdo, 1)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_mapping_that_can_be_given_no_two_entries_takes_nothing()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.DataSheet!.AdditionalSections["1381sub6"] = new() { ["ParameterName"] = "not read" };

        SrdoMapping.WhyNot(document, document.Srdo(1), 0x6120, 0).Should().Be(SrdoMappingRefusal.NoEntryLeft);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void There_is_no_other_pair_to_remove(int pair)
    {
        DeviceDocument document = SafetyDevice.Eds();
        FluentActions.Invoking(() => SrdoMapping.Remove(document, document.Srdo(1), pair)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void An_SRDO_without_a_direction_takes_both()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1301, 1).DefaultValue = "0";

        SrdoMapping.WhyNot(document, document.Srdo(1), 0x6200, 0).Should().Be(SrdoMappingRefusal.None);
    }

    [Fact]
    public void A_file_saved_after_a_change_has_the_pair()
    {
        string text = File.ReadAllText(TestFiles.PathOf("safety-encoder.eds"));
        DeviceDocument document = SafetyDevice.Eds();
        SrdoMapping.Add(document, document.Srdo(2), 0x6120, 0).Apply();

        ElectronicDataSheet saved = CanOpenFile.Eds.ReadString(CanOpenFile.Eds.UpdateString(text, document.DataSheet!));

        SrdoReader.Read(DeviceDocument.ForNewDataSheet("saved.eds", saved))[1].Pairs.Should().HaveCount(2);
    }

    [Fact]
    public void A_mapping_whose_entries_are_not_counted_cannot_be_changed()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1381, 0).DefaultValue = null;
        SrdoMapping.WhyFixed(document, document.Srdo(1)).Should().Be(SrdoMappingRefusal.NoMapping);
        document.Sub(0x1381, 0).DefaultValue = "200";
        SrdoMapping.WhyFixed(document, document.Srdo(1)).Should().Be(SrdoMappingRefusal.NoMapping);
        document.ObjectDictionary.Objects.Remove(0x1381);
        SrdoMapping.WhyFixed(document, document.Srdo(1)).Should().Be(SrdoMappingRefusal.NoMapping);
    }

    [Theory]
    [InlineData(null, "0x5609")]
    [InlineData("nothing", "0x5609")]
    [InlineData("0", "0x5609")]
    [InlineData("1", "22025")]
    public void The_signature_is_written_like_the_one_before_it(string? before, string after)
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x13FF, 1).DefaultValue = before;

        SrdoSignature.Store(document, document.Srdo(1))!.Apply();

        document.Sub(0x13FF, 1).DefaultValue.Should().Be(after);
    }

    [Fact]
    public void Links_of_a_new_document_follow_a_move_and_its_kept_section_only_where_it_says_the_same()
    {
        CanOpenObject holder = new() { Index = 0x2100, ParameterName = "Linked" };
        holder.ObjectLinks.AddRange([(ushort)0x2000, 0x2000, 0x2000]);
        var sheet = new ElectronicDataSheet();
        sheet.ObjectDictionary.Objects[0x2100] = holder;
        sheet.ObjectDictionary.Objects[0x2000] = new CanOpenObject { Index = 0x2000, ParameterName = "Target" };
        sheet.ObjectDictionary.ManufacturerObjects.AddRange([(ushort)0x2000, 0x2100]);
        Dictionary<string, string> section = new() { ["ObjectLinks"] = "3", ["1"] = "0x2000", ["2"] = "8192" };
        sheet.AdditionalSections["2100ObjectLinks"] = section;

        ObjectStructure.MoveObject(DeviceDocument.ForNewDataSheet("new.eds", sheet), 0x2000, 0x2001).Apply();

        holder.ObjectLinks.Should().Equal((ushort)0x2001, (ushort)0x2001, (ushort)0x2001);
        section.Values.Should().Equal("3", "0x2001", "8192");
    }

    [Fact]
    public void A_counterpart_that_forbids_it_is_not_mapped_and_one_that_says_nothing_is()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x6127, 1).SrdoMapping = false;
        document.Sub(0x6127, 1).SrdoMappingSpecified = true;
        SrdoMapping.WhyNot(document, document.Srdo(1), 0x6126, 1).Should().Be(SrdoMappingRefusal.NoInverted);

        document.Sub(0x6127, 1).SrdoMappingSpecified = false;
        SrdoMapping.WhyNot(document, document.Srdo(1), 0x6126, 1).Should().Be(SrdoMappingRefusal.None);
    }

    // An SRDO takes two entries at a time.
    [Theory]
    [InlineData("2", SrdoMappingRefusal.NoEntryLeft)]
    [InlineData("3", SrdoMappingRefusal.NoEntryLeft)]
    [InlineData("4", SrdoMappingRefusal.None)]
    [InlineData(null, SrdoMappingRefusal.None)]
    public void The_limit_of_the_count_holds_for_entries_that_are_there_already(string? limit, SrdoMappingRefusal expected)
    {
        DeviceDocument document = SafetyDevice.Dcf();
        SrdoMapping.Remove(document, document.Srdo(1), 1).Apply();
        document.Object(0x1381).SubObjects.Should().HaveCount(5, "a configuration keeps the entries");
        document.Sub(0x1381, 0).HighLimit = limit;

        SrdoMapping.WhyNot(document, document.Srdo(1), 0x6120, 0).Should().Be(expected);
    }
}
