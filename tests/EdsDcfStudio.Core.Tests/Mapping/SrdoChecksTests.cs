using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Tests.Mapping;

public sealed class SrdoChecksTests
{
    [Fact]
    public void The_sample_has_no_problem()
    {
        DeviceDocument document = SafetyDevice.Eds();

        SrdoReader.Read(document).SelectMany(s => SrdoChecks.Of(document, s)).Should().BeEmpty();
    }

    public static TheoryData<SrdoProblemKind, int?, Action<DeviceDocument>> Problems => new()
    {
        { SrdoProblemKind.Direction, null, d => d.Sub(0x1301, 1).DefaultValue = "3" },
        { SrdoProblemKind.CobIds, null, d => (d.Sub(0x1301, 5).DefaultValue, d.Sub(0x1301, 6).DefaultValue) = ("0xFF", "0x100") },
        { SrdoProblemKind.CobIds, null, d => (d.Sub(0x1301, 5).DefaultValue, d.Sub(0x1301, 6).DefaultValue) = ("0x181", "0x182") },
        { SrdoProblemKind.CobIds, null, d => (d.Sub(0x1301, 5).DefaultValue, d.Sub(0x1301, 6).DefaultValue) = ("0x102", "0x103") },
        { SrdoProblemKind.CobIds, null, d => d.Sub(0x1301, 6).DefaultValue = "0x104" },
        { SrdoProblemKind.Times, null, d => d.Sub(0x1301, 2).DefaultValue = "0" },
        { SrdoProblemKind.Times, null, d => d.Sub(0x1301, 3).DefaultValue = "0" },
        { SrdoProblemKind.HalfMissing, 2, d => d.Sub(0x1381, 0).DefaultValue = "3" },
        { SrdoProblemKind.HalfMissing, 2, d => d.Object(0x1381).SubObjects.Remove(4) }, // the count is still even
        { SrdoProblemKind.HalfMissing, 1, d => d.Object(0x1381).SubObjects.Remove(1) },
        { SrdoProblemKind.PairMissing, 1, d => Remove(d, 1, 2) },
        { SrdoProblemKind.PairMissing, 2, d => Remove(d, 3, 4) },
        { SrdoProblemKind.PairMissing, 3, d => d.Sub(0x1381, 0).DefaultValue = "6" },
        { SrdoProblemKind.PairMissing, 3, d => d.Sub(0x1381, 0).DefaultValue = "5" },
        { SrdoProblemKind.PairLength, 2, d => (d.Sub(0x1381, 4).DefaultValue, d.Object(0x6131).DataType) = ("0x61310010", CanOpenDataType.Unsigned16) },
        { SrdoProblemKind.ObjectMissing, 1, d => d.Sub(0x1381, 1).DefaultValue = "0" },
        { SrdoProblemKind.ObjectMissing, 2, d => d.ObjectDictionary.Objects.Remove(0x6131) },
        { SrdoProblemKind.NotMappable, 1, d => d.Object(0x6121).SrdoMapping = false },
        { SrdoProblemKind.ObjectLength, 1, d => d.Object(0x6120).DataType = CanOpenDataType.Unsigned8 },
        { SrdoProblemKind.Access, 1, d => d.Object(0x6120).AccessType = AccessType.WriteOnly },
        { SrdoProblemKind.Counterpart, 1, d => d.Object(0x6120).InvertedSrad = "0x613100" },
    };

    private static void Remove(DeviceDocument document, params byte[] subIndices)
        => Array.ForEach(subIndices, s => document.Object(0x1381).SubObjects.Remove(s));

    [Fact]
    public void Every_pair_that_is_missing_is_named_in_its_place()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1381, 0).DefaultValue = "8";
        Remove(document, 1, 4);

        SrdoChecks.Of(document, document.Srdo(1)).Should().Equal(
            new SrdoProblem(SrdoProblemKind.HalfMissing, 1), new SrdoProblem(SrdoProblemKind.HalfMissing, 2),
            new SrdoProblem(SrdoProblemKind.PairMissing, 3), new SrdoProblem(SrdoProblemKind.PairMissing, 4));
        SrdoReportFormats.Render(new SrdoReport(document, false, "Tool", "1", DateTimeOffset.UnixEpoch), ReportFormat.Markdown)
            .Should().Contain("Sub-index 0 counts the pair, but the file has neither its plain nor its inverted entry.");
    }

    [Theory]
    [InlineData("0")] // switched off
    [InlineData("2")] // the second pair is a reserve
    [InlineData("200")] // more than fits a frame: no number of pairs
    [InlineData(null)]
    public void What_the_number_of_entries_does_not_count_is_not_missing(string? count)
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1381, 0).DefaultValue = count;
        Remove(document, 3, 4);

        SrdoChecks.Of(document, document.Srdo(1)).Should().NotContain(p => p.Kind == SrdoProblemKind.PairMissing);
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void Every_problem_is_found(SrdoProblemKind expected, int? pair, Action<DeviceDocument> prepare)
    {
        DeviceDocument document = SafetyDevice.Eds();
        prepare(document);

        SrdoChecks.Of(document, document.Srdo(1)).Should().Contain(new SrdoProblem(expected, pair));
    }

    [Fact]
    public void Eight_bytes_are_the_most_a_frame_carries()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1381, 2).DefaultValue = "0x61210040";

        SrdoChecks.Of(document, document.Srdo(1)).Should().Contain(new SrdoProblem(SrdoProblemKind.TooLong)).And.Contain(new SrdoProblem(SrdoProblemKind.PairLength, 1));
    }

    [Fact]
    public void A_file_that_says_nothing_is_not_contradicted()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1301, 1).DefaultValue = "0"; // not used, so that the time says nothing
        document.Sub(0x1301, 2).DefaultValue = "0";
        document.Object(0x6120).SrdoMappingSpecified = false;
        document.Sub(0x6126, 1).SrdoMappingSpecified = false;
        document.Object(0x6130).InvertedSrad = null;
        document.Sub(0x1381, 3).DefaultValue = "0x00050008"; // a gap
        document.Sub(0x1381, 4).DefaultValue = "0x00050008";
        document.Object(0x6121).DataType = null;
        document.Sub(0x1302, 6).DefaultValue = null;

        SrdoChecks.Of(document, document.Srdo(1)).Should().BeEmpty();
        SrdoChecks.Of(document, document.Srdo(2)).Should().BeEmpty();
        document.ObjectDictionary.Objects.Remove(0x1301);
        SrdoChecks.Of(document, document.Srdo(1)).Should().BeEmpty();
    }

    [Fact]
    public void The_safety_objects_are_the_parameters_and_what_is_mapped()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Object(0x6200).SrdoMapping = false; // mapped all the same
        document.Sub(0x1381, 0).DefaultValue = "3"; // the fourth entry is not used, the third one is a gap
        document.Sub(0x1381, 3).DefaultValue = "0x00050008";
        document.Sub(0x1382, 1).DefaultValue = "0"; // nothing

        SafetyObjects.Of(document).Should().BeEquivalentTo(new ushort[]
        {
            0x1300, 0x1301, 0x1302, 0x1303, 0x1381, 0x1382, 0x1383, 0x13FE, 0x13FF, 0x6120, 0x6121, 0x6126, 0x6127, 0x6130, 0x6131, 0x6200, 0x6201,
        });
        SafetyObjects.Of(DeviceDocument.ForNewDataSheet("device.eds", new ElectronicDataSheet())).Should().BeEmpty();
    }

    [Fact]
    public void An_SRDO_that_is_switched_off_needs_no_identifiers()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1301, 1).DefaultValue = "0";
        document.Sub(0x1301, 5).DefaultValue = "0";
        document.Sub(0x1301, 6).DefaultValue = "0";

        SrdoChecks.Of(document, document.Srdo(1)).Should().BeEmpty();
    }
}
