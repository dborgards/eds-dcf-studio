using System.Globalization;
using System.Text;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Core.Tests.Mapping;

public sealed class SrdoReaderTests
{
    [Fact]
    public void An_SRDO_has_its_parameters_and_its_data_by_pairs()
    {
        IReadOnlyList<Srdo> srdos = SrdoReader.Read(SafetyDevice.Eds());

        srdos.Select(s => (s.Number, s.CommunicationIndex, s.MappingIndex, s.Direction, s.UsedBits, s.FreeBits)).Should().Equal(
            (1, 0x1301, 0x1381, SrdoDirection.Transmit, 24, 40), (2, 0x1302, 0x1382, SrdoDirection.Transmit, 16, 48), (3, 0x1303, 0x1383, SrdoDirection.Receive, 8, 56));
        Srdo first = srdos[0];
        (first.CycleTime!.Number, first.ValidationTime!.Number, first.PlainCobId!.Number, first.InvertedCobId!.Number, first.MappedCount).Should().Be((25u, 20u, 0x101u, 0x102u, 4u));
        first.Pairs.Select(p => (p.Number, p.Plain!.Raw, p.Inverted!.Raw, p.Plain.StartBit, p.Inverted.StartBit)).Should().Equal(
            (1, "0x61200010", "0x61210010", 0, 0), (2, "0x61300008", "0x61310008", 16, 16));
        srdos.Select(s => s.SignatureState).Should().Equal(SrdoSignatureState.Matches, SrdoSignatureState.Matches, SrdoSignatureState.Differs);
    }

    [Fact]
    public void Of_a_configuration_the_configured_values_count()
        => SafetyDevice.Dcf().Srdo(3).CycleTime.Should().Be(new PdoParameter(2, "100", 100));

    [Theory]
    [InlineData("$NODEID+0x101", null)] // no node-ID to put in
    [InlineData("-1", null)]
    [InlineData("0x100000000", null)]
    [InlineData("0xFFFFFFFF", 0xFFFFFFFFu)]
    public void Only_what_fits_a_parameter_is_its_number(string raw, uint? expected)
    {
        DeviceDocument document = SafetyDevice.Dcf();
        document.Commissioning!.NodeId = 0;
        document.Sub(0x1301, 5).DefaultValue = raw;

        document.Srdo(1).PlainCobId.Should().Be(new PdoParameter(5, raw, expected));
    }

    [Fact]
    public void The_structure_sub_index_FF_is_no_entry()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Object(0x1381).SubObjects[0xFF] = new CanOpenSubObject { SubIndex = 0xFF, DefaultValue = "0x61200010" };

        document.Srdo(1).Entries.Should().HaveCount(4);
    }

    [Fact]
    public void One_of_the_two_parameters_makes_an_SRDO()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.ObjectDictionary.Objects.Remove(0x1301);
        document.ObjectDictionary.Objects.Remove(0x1382);

        document.Srdo(1).Should().Match<Srdo>(s => !s.HasCommunication && s.HasMapping && s.Direction == SrdoDirection.Unknown);
        document.Srdo(2).Should().Match<Srdo>(s => s.HasCommunication && !s.HasMapping && s.Pairs.Count == 0 && s.MappedCount == null);
    }

    [Fact]
    public void A_device_without_SRDOs_has_none()
    {
        SrdoReader.HasAny(SafetyDevice.Eds()).Should().BeTrue();
        DeviceDocument other = DeviceDocument.ForNewDataSheet("device.eds", new ElectronicDataSheet());
        SrdoReader.HasAny(other).Should().BeFalse();
        SrdoReader.Read(other).Should().BeEmpty();
        other.ObjectDictionary.Objects[0x13C0] = new CanOpenObject { Index = 0x13C0 };
        SrdoReader.HasAny(other).Should().BeTrue();
    }

    [Theory]
    [InlineData("0", SrdoDirection.Off)]
    [InlineData("3", SrdoDirection.Unknown)]
    [InlineData(null, SrdoDirection.Unknown)]
    public void The_direction_can_be_off_or_unknown(string? value, SrdoDirection expected)
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1301, 1).DefaultValue = value;

        document.Srdo(1).Direction.Should().Be(expected);
    }

    [Fact]
    public void An_entry_that_is_not_counted_belongs_to_no_pair()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1381, 0).DefaultValue = "3";
        document.Sub(0x1381, 4).DefaultValue = null;

        Srdo srdo = document.Srdo(1);

        srdo.Entries.Should().HaveCount(4);
        srdo.Entries[3].IsActive.Should().BeFalse();
        srdo.Pairs[1].Should().Match<SrdoPair>(p => p.Inverted == null && p.HasSameLength);
    }

    [Fact]
    public void An_inverted_entry_without_its_plain_one_is_a_pair_too()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Object(0x1382).SubObjects.Remove(1);
        document.Sub(0x1382, 2).DefaultValue = "0x7FFF0010";

        Srdo srdo = document.Srdo(2);

        srdo.UsedBits.Should().Be(0);
        srdo.Pairs.Single().Should().Match<SrdoPair>(p => p.Number == 1 && p.Plain == null && p.Inverted!.SubIndex == 2);
        SrdoChecks.Of(document, srdo).Should().Contain(new SrdoProblem(SrdoProblemKind.HalfMissing, 1)).And.Contain(new SrdoProblem(SrdoProblemKind.ObjectMissing, 1));
    }

    [Fact]
    public void The_check_value_of_CRC_16_XMODEM_comes_out()
        => SrdoSignature.Crc(Encoding.ASCII.GetBytes("123456789")).Should().Be(0x31C3);

    // Manual of the encoder SIKO SGH25 with CANopen Safety, the example for the signature of SRDO 2.
    [Fact]
    public void The_signature_of_a_published_example_comes_out()
        => SafetyDevice.Eds().Srdo(2).CalculatedSignature.Should().Be(0xB5BA);

    // Manual TXN/TXSN 15469 of the encoders by TWK: the default signatures, with the default parameters for node 1.
    [Theory]
    [InlineData("0x101", "0x102", 0x250D, new[] { "0x61200108", "0x61210108", "0x61200208", "0x61210208", "0x61200308", "0x61210308", "0x61200408", "0x61210408" })]
    [InlineData("0x141", "0x142", 0x597B, new[] { "0x61240108", "0x61250108", "0x61240208", "0x61250208" })]
    public void The_default_signatures_of_an_encoder_come_out(string plain, string inverted, int expected, string[] mapping)
    {
        DeviceDocument document = SafetyDevice.Eds();
        (document.Sub(0x1301, 1).DefaultValue, document.Sub(0x1301, 2).DefaultValue, document.Sub(0x1301, 3).DefaultValue) = ("1", "25", "20");
        (document.Sub(0x1301, 5).DefaultValue, document.Sub(0x1301, 6).DefaultValue) = (plain, inverted);
        document.Sub(0x1381, 0).DefaultValue = mapping.Length.ToString(CultureInfo.InvariantCulture);
        for (byte entry = 1; entry <= mapping.Length; entry++)
        {
            document.Object(0x1381).SubObjects[entry] = new CanOpenSubObject { SubIndex = entry, DefaultValue = mapping[entry - 1] };
        }

        document.Srdo(1).CalculatedSignature.Should().Be((ushort)expected);
    }

    // Devices write the COB-IDs of an SRDO with a factor, since each node takes two CAN-IDs in a row.
    [Fact]
    public void COB_IDs_with_a_factor_count_with_the_node_id()
    {
        DeviceDocument numbers = SafetyDevice.Dcf(), formulas = SafetyDevice.Dcf();
        numbers.Commissioning!.NodeId = formulas.Commissioning!.NodeId = 28;
        Set(numbers, "0x137", "0x138");
        Set(formulas, "0xFF+2*$NODEID", "$NODEID*2+0x100");

        formulas.Srdo(1).CalculatedSignature.Should().NotBeNull().And.Be(numbers.Srdo(1).CalculatedSignature);

        static void Set(DeviceDocument document, string plain, string inverted)
        {
            foreach ((byte subIndex, string value) in new[] { ((byte)5, plain), ((byte)6, inverted) })
            {
                CanOpenSubObject cobId = document.Sub(0x1301, subIndex);
                (cobId.DefaultValue, cobId.ParameterValue) = (value, null);
            }
        }
    }

    [Fact]
    public void Signatures_of_SRDOs_that_are_not_there_are_found()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x13FF, 3).DefaultValue = "0x5BBF";
        SrdoSignature.WithoutSrdo(document).Should().BeEmpty();

        document.ObjectDictionary.Objects.Remove(0x1303);
        SrdoSignature.WithoutSrdo(document).Should().BeEmpty("the mapping of SRDO 3 is still there");
        document.ObjectDictionary.Objects.Remove(0x1383);
        SrdoSignature.WithoutSrdo(document).Should().Equal(3);

        document.Sub(0x13FF, 3).DefaultValue = "0";
        SrdoSignature.WithoutSrdo(document).Should().BeEmpty();
        document.ObjectDictionary.Objects.Remove(0x13FF);
        SrdoSignature.WithoutSrdo(document).Should().BeEmpty();
    }

    [Fact]
    public void The_transmission_type_is_not_part_of_the_signature()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1302, 4).DefaultValue = "1";

        document.Srdo(2).SignatureState.Should().Be(SrdoSignatureState.Matches);
    }

    [Theory]
    [InlineData((ushort)0x1302, (byte)2, null)]
    [InlineData((ushort)0x1302, (byte)3, "256")] // more than the parameter holds
    [InlineData((ushort)0x1302, (byte)5, "$NODEID+text")]
    [InlineData((ushort)0x1382, (byte)0, "129")]
    [InlineData((ushort)0x1382, (byte)2, "text")]
    public void Without_all_values_there_is_no_signature(ushort index, byte subIndex, string? value)
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(index, subIndex).DefaultValue = value;

        Srdo srdo = document.Srdo(2);

        srdo.MissingValues.Should().Contain((index, subIndex));
        srdo.CalculatedSignature.Should().BeNull();
        srdo.SignatureState.Should().Be(SrdoSignatureState.NotCalculable);
        SrdoSignature.Store(document, srdo).Should().BeNull();
    }

    // As manufacturers write it: the COB-IDs of the EDS are formulas, the signature is that of one node-ID.
    private static DeviceDocument WithFormulas(string plain = "0xFF+2*$NODEID", string inverted = "0x100+2*$NODEID", string? signature = "0x5609")
    {
        DeviceDocument document = SafetyDevice.Eds();
        (document.Sub(0x1301, 5).DefaultValue, document.Sub(0x1301, 6).DefaultValue) = (plain, inverted);
        document.Sub(0x13FF, 1).DefaultValue = signature;
        return document;
    }

    [Theory]
    [InlineData("0xFF+2*$NODEID", "0x100+2*$NODEID", 1)]
    [InlineData("$NODEID+0xDB", "$NODEID+0xDC", 38)]
    public void A_signature_of_a_file_without_a_node_id_is_checked_with_each(string plain, string inverted, int expected)
    {
        Srdo srdo = WithFormulas(plain, inverted).Srdo(1);

        srdo.CalculatedSignature.Should().BeNull();
        srdo.SignatureNodeId.Should().Be((byte)expected);
        srdo.SignatureState.Should().Be(SrdoSignatureState.MatchesNodeId);
    }

    [Theory]
    [InlineData("0x1234", SrdoSignatureState.Differs)]
    [InlineData("0x0000", SrdoSignatureState.DependsOnNodeId)]
    [InlineData(null, SrdoSignatureState.Missing)]
    public void Without_a_node_id_that_fits_the_signature_of_the_first_is_known(string? stored, SrdoSignatureState expected)
    {
        DeviceDocument document = WithFormulas(signature: stored);

        document.Srdo(1).SignatureState.Should().Be(expected);
        document.Srdo(1).SignatureNodeId.Should().BeNull();
        document.Srdo(1).SignatureExample.Should().Be(((byte)1, (ushort)0x5609));
        SrdoSignature.Store(document, document.Srdo(1)).Should().BeNull("nobody knows the node-ID");
    }

    [Fact]
    public void Node_ids_a_formula_has_no_value_for_are_skipped()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1301, 2).DefaultValue = "$NODEID-10"; // 25 ms with node-ID 35, below 0 up to 9

        Srdo srdo = document.Srdo(1);
        srdo.SignatureExample!.Value.NodeId.Should().Be(10);
        srdo.SignatureNodeId.Should().Be(35);
        srdo.SignatureState.Should().Be(SrdoSignatureState.MatchesNodeId);
    }

    [Theory]
    [InlineData("$NODEID+0x5608", SrdoSignatureState.MatchesNodeId)]
    [InlineData("$NODEID+0x1000", SrdoSignatureState.Differs)]
    [InlineData("$NODEID+text", SrdoSignatureState.Unreadable)]
    [InlineData("garbage", SrdoSignatureState.Unreadable)]
    public void A_stored_value_that_is_no_number_is_not_a_missing_one(string stored, SrdoSignatureState expected)
    {
        DeviceDocument formulas = WithFormulas(signature: stored), numbers = SafetyDevice.Eds();
        numbers.Sub(0x13FF, 1).DefaultValue = stored;

        formulas.Srdo(1).SignatureState.Should().Be(expected);
        numbers.Srdo(1).SignatureState.Should().Be(expected);
        SrdoSignature.Right(formulas).Should().NotContainKey(1);
        (SrdoSignature.Store(numbers, numbers.Srdo(1)) is null).Should().Be(expected == SrdoSignatureState.MatchesNodeId);

        numbers.Sub(0x1301, 2).DefaultValue = null;
        numbers.Srdo(1).SignatureState.Should().Be(stored.EndsWith("text", StringComparison.Ordinal) || stored == "garbage"
            ? SrdoSignatureState.Unreadable
            : SrdoSignatureState.NotCalculable);
    }

    [Fact]
    public void A_signature_that_is_a_formula_does_not_follow_in_a_configuration_either()
    {
        DeviceDocument document = SafetyDevice.Dcf();
        document.Commissioning!.NodeId = 1;
        document.Sub(0x13FF, 1).ParameterValue = "$NODEID+0x5608";
        document.Srdo(1).SignatureState.Should().Be(SrdoSignatureState.Matches);

        SrdoSignature.Right(document).Keys.Should().NotContain(1).And.Contain(2);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    public void Without_a_signature_the_first_node_id_with_a_value_is_the_example(string? stored)
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1301, 2).DefaultValue = "$NODEID-10";
        document.Sub(0x13FF, 1).DefaultValue = stored;

        document.Srdo(1).SignatureExample!.Value.NodeId.Should().Be(10);
        document.Srdo(1).SignatureNodeId.Should().BeNull();
    }

    [Fact]
    public void A_formula_that_gives_0_is_a_signature_unlike_a_0()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1301, 2).DefaultValue = "37239"; // the signature of these parameters is 0
        document.Sub(0x13FF, 1).DefaultValue = "$NODEID-1";

        document.Srdo(1).CalculatedSignature.Should().Be(0);
        document.Srdo(1).SignatureNodeId.Should().Be(1);
        document.Srdo(1).SignatureState.Should().Be(SrdoSignatureState.MatchesNodeId);
    }

    [Fact]
    public void A_signature_of_one_node_id_stays_that_of_the_same()
    {
        DeviceDocument document = WithFormulas();
        IReadOnlyDictionary<int, RightSignature> right = SrdoSignature.Right(document);
        right[1].Should().Be(new RightSignature("0x5609", 1));
        SrdoSignature.Outdated(document, right).Should().BeEmpty();

        // The stored signature now fits node-ID 2.
        (document.Sub(0x1301, 5).DefaultValue, document.Sub(0x1301, 6).DefaultValue) = ("0xFD+2*$NODEID", "0xFE+2*$NODEID");
        document.Srdo(1).SignatureNodeId.Should().Be(2);
        SrdoSignature.Store(document, SrdoSignature.Outdated(document, right).Single())!.Apply();
        document.Srdo(1).SignatureNodeId.Should().Be(1);
    }

    [Fact]
    public void Storing_a_signature_can_be_taken_back()
    {
        DeviceDocument eds = SafetyDevice.Eds(), dcf = SafetyDevice.Dcf();
        SrdoSignatureChange inEds = SrdoSignature.Store(eds, eds.Srdo(3))!, inDcf = SrdoSignature.Store(dcf, dcf.Srdo(3))!;
        inEds.Apply();
        inDcf.Apply();

        inEds.Number.Should().Be(3);
        eds.Sub(0x13FF, 3).DefaultValue.Should().Be("0x122E");
        dcf.Sub(0x13FF, 3).Should().Match<CanOpenSubObject>(s => s.DefaultValue == "0x0000" && s.ParameterValue != null);
        dcf.Srdo(3).SignatureState.Should().Be(SrdoSignatureState.Matches);
        SrdoSignature.Store(eds, eds.Srdo(3)).Should().BeNull("it is stored");

        inEds.Revert();
        inDcf.Revert();
        eds.Sub(0x13FF, 3).DefaultValue.Should().Be("0x0000");
        dcf.Sub(0x13FF, 3).ParameterValue.Should().BeNullOrEmpty();
    }

    [Fact]
    public void A_signature_is_written_in_the_notation_of_the_one_before()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x13FF, 2).DefaultValue = "17";
        SrdoSignature.Store(document, document.Srdo(2))!.Apply();

        document.Sub(0x13FF, 2).DefaultValue.Should().Be("46522");
    }

    [Fact]
    public void A_signature_without_a_place_that_can_be_written_is_not_stored()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Object(0x13FF).CompactSubObj = 3;
        SrdoSignature.Store(document, document.Srdo(3)).Should().BeNull("the default is that of all entries");
        document.Object(0x13FF).SubObjects.Remove(3);
        document.Srdo(3).SignatureState.Should().Be(SrdoSignatureState.Missing);
        SrdoSignature.Store(document, document.Srdo(3)).Should().BeNull();
        document.ObjectDictionary.Objects.Remove(0x13FF);
        SrdoSignature.Store(document, document.Srdo(3)).Should().BeNull();

        DeviceDocument dcf = SafetyDevice.Dcf();
        dcf.Sub(0x13FF, 3).AccessType = AccessType.ReadOnly;
        SrdoSignature.Store(dcf, dcf.Srdo(3)).Should().BeNull();
        dcf.Sub(0x13FF, 3).AccessType = AccessType.Constant;
        SrdoSignature.Store(dcf, dcf.Srdo(3)).Should().BeNull();
    }

    [Fact]
    public void Only_a_signature_that_was_right_goes_out_of_date()
    {
        DeviceDocument document = SafetyDevice.Eds();
        IReadOnlyDictionary<int, RightSignature> right = SrdoSignature.Right(document);
        right.Keys.Should().Equal(1, 2);
        SrdoSignature.Outdated(document, right).Should().BeEmpty();

        document.Sub(0x1301, 2).DefaultValue = "30";
        document.Sub(0x1302, 2).DefaultValue = "30";
        document.Sub(0x1303, 2).DefaultValue = "30";
        document.Sub(0x13FF, 2).DefaultValue = "0x1234"; // somebody wrote it

        SrdoSignature.Outdated(document, right).Select(s => s.Number).Should().Equal(1);
        SrdoSignature.Outdated(document, new Dictionary<int, RightSignature>()).Should().BeEmpty();
    }
}
