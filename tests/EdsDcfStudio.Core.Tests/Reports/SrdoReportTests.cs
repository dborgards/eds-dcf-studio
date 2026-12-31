using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Tests.Mapping;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class SrdoReportTests
{
    private static string Render(DeviceDocument document, ReportFormat format = ReportFormat.Markdown)
        => SrdoReportFormats.Render(new SrdoReport(document, false, "Tool", "1", DateTimeOffset.UnixEpoch), format);

    [Fact]
    public void The_report_has_the_parameters_the_pairs_and_says_what_it_is_not()
    {
        string text = Render(SafetyDevice.Eds());

        text.Should().StartWith("# Safety-relevant parameters: safety-encoder.eds")
            .And.Contain("It is no assessment of functional safety")
            .And.Contain("- **Configuration valid (0x13FE):** 0")
            .And.Contain("| 2 | 0x1302, 0x1382 | transmit | 0x00000111 | 0x00000112 | 25 ms | 20 ms | 16 of 64 bits | 0xB5BA | 0xB5BA | matches |")
            .And.Contain("| receive |").And.Contain("| differs |")
            .And.Contain("| 1 | 2 | plain | 16–23 | 0x6130:00 | Safety status | UNSIGNED8 | ro |")
            .And.Contain("| 2 | 1 | inverted | 0–15 | 0x6127:01 | Safety speed, inverted / Speed channel 1, inverted | INTEGER16 | ro |")
            .And.Contain("No findings.").And.NotContain("Node-ID");
        Render(SafetyDevice.Eds(), ReportFormat.Html).Should().StartWith("<!DOCTYPE html>").And.Contain("<h2>SRDOs</h2>");
    }

    [Fact]
    public void Formulas_that_have_no_node_id_in_common_are_not_said_to_differ()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1301, 3).DefaultValue = "$NODEID+250"; // one byte: node-ID 1 to 5
        document.Sub(0x13FF, 1).DefaultValue = "$NODEID-10"; // from node-ID 10 on
        document.Srdo(1).SignatureState.Should().Be(SrdoSignatureState.NotComparable);
        Render(document).Should().Contain("| $NODEID-10 | – | cannot be compared for any node-ID |");

        document.Sub(0x13FF, 1).DefaultValue = "$NODEID-3";
        document.Srdo(1).SignatureState.Should().Be(SrdoSignatureState.Differs);
    }

    [Fact]
    public void A_signature_without_its_SRDO_is_a_finding()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.ObjectDictionary.Objects.Remove(0x1302);
        document.ObjectDictionary.Objects.Remove(0x1382);

        Render(document).Should().Contain("| 2 | – | 0x13FF has a signature for this SRDO, which the file does not describe. |").And.NotContain("No findings.");
    }

    [Fact]
    public void Gaps_in_the_file_are_named()
    {
        DeviceDocument document = SafetyDevice.Dcf();
        document.Object(0x13FE).ParameterValue = "0xA5";
        document.Object(0x1301).SubObjects.Remove(2);
        document.Sub(0x1301, 1).DefaultValue = "0";
        document.Sub(0x1301, 3).DefaultValue = "text";
        document.Sub(0x1301, 5).DefaultValue = "$NODEID+0x101";
        document.Sub(0x1381, 0).DefaultValue = "3";
        document.Sub(0x1381, 1).DefaultValue = "0x00050008";
        document.Sub(0x1381, 2).DefaultValue = "0";
        document.ObjectDictionary.Objects.Remove(0x6130);
        document.Object(0x13FF).SubObjects.Remove(1);
        document.ObjectDictionary.Objects.Remove(0x1382);
        document.ObjectDictionary.Objects.Remove(0x1303);

        string text = Render(document);

        text.Should().Contain("- **Node-ID:** 5").And.Contain("0xA5")
            .And.Contain("| 1 | 0x1301, 0x1381 | not used | $NODEID+0x101 (0x106) | 0x00000102 | – | text |").And.Contain("| not stored |")
            .And.Contain("| 1 | 1 | plain | 0–7 | 0x0005:00 | gap | UNSIGNED8 | – |")
            .And.Contain("| 1 | 1 | inverted | – | 0 | no object | – | – |")
            .And.Contain("not in the object dictionary")
            .And.Contain("| cannot be calculated |").And.Contain("| 3 | 0x1383 | not stated | – | – |");
    }

    [Fact]
    public void A_configuration_without_a_node_id_shows_COB_IDs_as_they_are_written()
    {
        DeviceDocument document = SafetyDevice.Dcf();
        document.Commissioning!.NodeId = 0;
        document.Sub(0x1301, 5).DefaultValue = "$NODEID+0x101";

        Render(document).Should().NotContain("Node-ID:").And.Contain("| transmit | $NODEID+0x101 | 0x00000102 |");
    }

    [Fact]
    public void Every_finding_is_put_into_words()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Sub(0x1301, 1).DefaultValue = "7";
        document.Sub(0x1301, 2).DefaultValue = "0";
        document.Sub(0x1301, 5).DefaultValue = "0x100";
        document.Sub(0x1381, 0).DefaultValue = "3";
        document.Sub(0x1381, 1).DefaultValue = "0x61200040";
        document.Object(0x6120).InvertedSrad = "0x613100";
        document.Object(0x6121).SrdoMapping = false;
        document.ObjectDictionary.Objects.Remove(0x6130);
        document.Object(0x6200).AccessType = AccessType.ReadOnly;

        string text = Render(document);

        foreach (string finding in new[] { "none of 0, 1 and 2", "no pair of an odd", "is 0.", "or the inverted entry is missing", "than a CAN frame", "same length", "not in the object dictionary.", "SRDOMapping of", "not the one of the object's", "does not fit the direction", "names another object" })
        {
            text.Should().Contain(finding);
        }
    }

    [Fact]
    public void A_file_without_SRDOs_says_so_and_without_a_configuration_object_nothing_about_it()
    {
        DeviceDocument document = DeviceDocument.ForNewDataSheet("device.eds", new ElectronicDataSheet());
        Render(document).Should().Contain("The file describes no SRDO.").And.NotContain("0x13FE");
        document.ObjectDictionary.Objects[0x13FE] = new CanOpenObject { Index = 0x13FE };
        Render(document).Should().Contain("(0x13FE):** –");
        document.ObjectDictionary.Objects[0x1301] = new CanOpenObject { Index = 0x1301 };
        Render(document).Should().NotContain("Mapped objects");
        FluentActions.Invoking(() => Render(document, ReportFormat.Json)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_comparison_can_be_of_the_safety_configuration_only()
    {
        DeviceDocument left = SafetyDevice.Dcf(), right = SafetyDevice.Dcf();
        right.Sub(0x1301, 2).ParameterValue = "50";
        right.Object(0x2100).ParameterValue = "20";
        right.FileInfo.Description = "Other";
        ComparisonFilter filter = new(SafetyObjects: SafetyObjects.Of(left));
        IReadOnlyList<ComparisonEntry> all = DocumentComparison.Compare(left, right);

        all.Should().HaveCount(3);
        filter.Apply(all).Select(e => e.Address).Should().Equal("0x1301:02");
        ComparedDocument Of(DeviceDocument d) => new(d.FileName, d.FilePath, d.Format, false);
        ComparisonReportFormats.Render(new ComparisonReport(Of(left), Of(right), all, filter, "Tool", "1", DateTimeOffset.UnixEpoch), ReportFormat.Markdown)
            .Should().Contain("everything that is not safety-relevant");
    }

    [Fact]
    public void The_PDF_says_the_same()
    {
        var report = new SrdoReport(SafetyDevice.Eds(), false, "Tool", "1", DateTimeOffset.UnixEpoch);

        SrdoReportFormats.Document(report).ShouldSayWhat(SrdoReportFormats.Render(report, ReportFormat.Markdown));
    }

    [Theory]
    [InlineData("0x5609", "matches with node-ID 1")]
    [InlineData("0x1234", "differs for every node-ID")]
    [InlineData("garbage", "stored value is no number")]
    [InlineData(null, "not stored, depends on the node-ID")]
    [InlineData("0x0000", "depends on the node-ID")]
    public void Without_a_node_id_the_result_says_which_one_the_signature_is_right_for(string? stored, string expected)
    {
        DeviceDocument document = SafetyDevice.Eds();
        (document.Sub(0x1301, 5).DefaultValue, document.Sub(0x1301, 6).DefaultValue) = ("0xFF+2*$NODEID", "0x100+2*$NODEID");
        document.Sub(0x13FF, 1).DefaultValue = stored;

        Render(document).Should().Contain($"| {stored ?? "–"} | – | {expected} |");
    }
}
