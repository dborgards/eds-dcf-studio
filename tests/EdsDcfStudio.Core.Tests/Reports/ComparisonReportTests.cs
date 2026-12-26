using EdsDcfNet;
using EdsDcfNet.Compatibility;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class ComparisonReportTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 22, 8, 30, 15, TimeSpan.FromHours(1));

    private static readonly ComparisonEntry[] Entries =
    [
        new(DifferenceKind.Changed, null, null, "[DeviceInfo]", DifferenceCategory.Value,
            [new("RevisionNumber", "1", "2", DifferenceCategory.Value)]),
        new(DifferenceKind.Changed, 0x1018, 1, "Vendor | <ID>", DifferenceCategory.Value,
        [
            new("DefaultValue", string.Empty, "0x10", DifferenceCategory.Value),
            new("ParameterName", "Vendor", "Vendor | <ID>", DifferenceCategory.Description),
            new(AttributeDifference.ObjectList, "OptionalObjects", "MandatoryObjects", DifferenceCategory.Structure),
        ]),
        new(DifferenceKind.Removed, 0x2000, null, "Old", DifferenceCategory.Structure, [], 3),
        new(DifferenceKind.Added, 0x2100, null, "New", DifferenceCategory.Structure, []),
    ];

    private static ComparisonReport Sample(
        ComparisonFilter? filter = null,
        DeviceDescriptionFormat right = DeviceDescriptionFormat.Eds,
        params ComparisonEntry[] entries)
        => new(
            new ComparedDocument("a_1.eds", "/work/a_1.eds", DeviceDescriptionFormat.Eds),
            new ComparedDocument("b.x", null, right, HasUnsavedChanges: true),
            entries,
            filter ?? new ComparisonFilter(),
            "EdsDcf Studio",
            "1.4.0",
            Stamp);

    [Fact]
    public void The_Markdown_report_has_the_facts_and_a_row_for_each_attribute()
    {
        string text = ComparisonReportFormats.Render(Sample(entries: Entries), ReportFormat.Markdown);

        text.Should().Be("""
            # Comparison: a\_1.eds and b.x

            - **Left:** /work/a\_1.eds (EDS)
            - **Right:** b.x (EDS, with unsaved changes)
            - **Tool:** EdsDcf Studio 1.4.0
            - **Generated:** 2026-12-22T07:30:15Z

            **Summary:** 1 only left, 1 only right, 2 changed.

            | Difference | Index | Name | Attribute | Left | Right |
            | --- | --- | --- | --- | --- | --- |
            | Changed |  | [DeviceInfo] | RevisionNumber | 1 | 2 |
            | Changed | 0x1018:01 | Vendor \| &lt;ID&gt; | DefaultValue | – | 0x10 |
            | Changed | 0x1018:01 | Vendor \| &lt;ID&gt; | ParameterName | Vendor | Vendor \| &lt;ID&gt; |
            | Changed | 0x1018:01 | Vendor \| &lt;ID&gt; | Object list | OptionalObjects | MandatoryObjects |
            | Only left | 0x2000 | Old (3 sub-objects) |  | | |
            | Only right | 0x2100 | New |  | | |

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void The_HTML_report_encodes_what_comes_from_the_files_and_joins_the_cells_of_an_object()
    {
        string html = ComparisonReportFormats.Render(Sample(entries: Entries), ReportFormat.Html);

        html.Should().StartWith("<!DOCTYPE html>\n").And.EndWith("</html>\n").And.NotContain("\r").And.NotContain("<ID>").And.NotContain("<script");
        html.Should().Contain("<title>Comparison: a_1.eds and b.x</title>");
        html.Should().Contain("<td rowspan=\"3\">Vendor | &lt;ID&gt;</td>");
        html.Should().Contain("<dt>Right</dt><dd>b.x (EDS, with unsaved changes)</dd>");
        html.Split("<tr>").Length.Should().Be(html.Split("</tr>").Length);
        html.Split("<tbody>").Should().HaveCount(Entries.Length + 1);
    }

    [Theory]
    [InlineData(ReportFormat.Html)]
    [InlineData(ReportFormat.Markdown)]
    public void The_report_follows_the_filter_and_names_what_it_leaves_out(ReportFormat format)
    {
        ComparisonReport report = Sample(new ComparisonFilter(Structure: false, Descriptions: false), entries: Entries);

        string text = ComparisonReportFormats.Render(report, format);

        text.Should().Contain("Not shown").And.Contain("structure, descriptive text");
        text.Should().Contain("0 only left, 0 only right, 2 changed.");
        text.Should().Contain("DefaultValue").And.NotContain("ParameterName").And.NotContain("Object list").And.NotContain("0x2000");
    }

    [Theory]
    [InlineData(ReportFormat.Html)]
    [InlineData(ReportFormat.Markdown)]
    public void Without_differences_there_is_no_table(ReportFormat format)
    {
        ComparisonReportFormats.Render(Sample(), format).Should().Contain("No differences.").And.NotContain("Attribute");
        ComparisonReportFormats.Render(Sample(new ComparisonFilter(false, false, false), entries: Entries), format)
            .Should().Contain("No differences of the kinds shown.").And.NotContain("Attribute");
    }

    [Theory]
    [InlineData(DeviceDescriptionFormat.Eds, false, false)]
    [InlineData(DeviceDescriptionFormat.Dcf, false, true)]
    [InlineData(DeviceDescriptionFormat.Xdd, true, false)]
    [InlineData(DeviceDescriptionFormat.Xdc, true, true)]
    public void A_mixed_pair_says_what_was_not_compared(DeviceDescriptionFormat right, bool syntaxes, bool kinds)
    {
        string text = ComparisonReportFormats.Render(Sample(right: right), ReportFormat.Markdown);

        text.Contains("both file formats", StringComparison.Ordinal).Should().Be(syntaxes);
        text.Contains("commissioning data", StringComparison.Ordinal).Should().Be(kinds);
    }

    [Theory]
    [InlineData(ReportFormat.Sarif)]
    [InlineData(ReportFormat.Json)]
    public void There_is_no_report_for_pipelines(ReportFormat format)
    {
        Action render = () => ComparisonReportFormats.Render(Sample(), format);

        render.Should().Throw<ArgumentOutOfRangeException>();
        ComparisonReportFormats.All.Should().NotContain(format);
    }

    // Rated by the real rules: the sample device against itself with one change each.
    private static ComparisonReport Rated(Action<ElectronicDataSheet> change, ComparisonFilter? filter = null)
    {
        DeviceDocument left = Device(_ => { });
        DeviceDocument right = Device(change);
        ComparisonReport plain = Sample(filter, entries: [.. DocumentComparison.Compare(left, right)]);
        return new ComparisonReport(
            plain.Left, plain.Right, plain.AllEntries, plain.Filter, plain.ToolName, plain.ToolVersion, plain.GeneratedAt, CompatibilityAssessment.Create(left, right));

        static DeviceDocument Device(Action<ElectronicDataSheet> change)
        {
            string text = File.ReadAllText(TestFiles.SampleEds);
            ElectronicDataSheet model = CanOpenFile.Eds.ReadString(text);
            change(model);
            return DeviceDocument.ForDataSheet("a.eds", DeviceDescriptionFormat.Eds, model, text);
        }
    }

    private static void ChangeOneOfEach(ElectronicDataSheet device)
    {
        device.ObjectDictionary.Objects[0x1000].ParameterName = "Type";
        device.ObjectDictionary.Objects[0x1017].DefaultValue = "777";
        device.ObjectDictionary.Objects[0x3000] = new CanOpenObject { Index = 0x3000, ParameterName = "New" };
        device.ObjectDictionary.Objects.Remove(0x2000);
        device.ObjectDictionary.ManufacturerObjects.Remove(0x2000);
    }

    [Fact]
    public void A_rated_Markdown_report_has_the_verdict_and_the_most_severe_first()
    {
        string text = ComparisonReportFormats.Render(Rated(ChangeOneOfEach), ReportFormat.Markdown);

        text.Should().Contain("**Compatibility:** Not compatible: 1 breaking, 1 to review, 1 extension, 1 editorial. The left file is the one in use, the right one is to replace it.");
        text.Should().Contain("| Left | Right | Rating | Why |\n| --- | --- | --- | --- | --- | --- | --- | --- |\n| Only left | 0x2000 |");
        text.Should().Contain("| | | Breaking | Object or sub-object removed. Every access to it now ends with an SDO abort. |\n| Changed | 0x1017 |");
        text.Should().Contain("| 777 | To review | ").And.Contain("| | | Extension | ").And.Contain("| Type | Editorial | ");
    }

    [Fact]
    public void A_report_for_machines_has_the_verdict_for_each()
    {
        ComparisonReport rated = Rated(ChangeOneOfEach);
        rated = rated with { RatedFor = "/line_1/machine.dcf", Configurations = [new("/line_1/machine.dcf", rated.Compatibility!), new("/a<b.dcf", rated.Compatibility!)] };
        const string Verdict = "Not compatible: 1 breaking, 1 to review, 1 extension, 1 editorial.";

        string text = ComparisonReportFormats.Render(rated, ReportFormat.Markdown);
        text.Should().Contain("**Compatibility:** For machine.dcf: " + Verdict).And.Contain("| Configuration | Verdict |\n| --- | --- |\n").And.Contain("machine.dcf | " + Verdict + " |\n");

        string html = ComparisonReportFormats.Render(rated, ReportFormat.Html);
        html.Should().Contain("For machine.dcf: " + Verdict).And.Contain("<th>Configuration</th><th>Verdict</th>").And.Contain("<td>/a&lt;b.dcf</td><td>" + Verdict + "</td>");
    }

    [Theory]
    [InlineData(ReportFormat.Html)]
    [InlineData(ReportFormat.Markdown)]
    public void A_report_for_machines_says_what_limits_a_verdict(ReportFormat format)
    {
        ComparisonReport rated = Rated(ChangeOneOfEach);
        rated = rated with
        {
            Compatibility = null,
            RatedFor = "/gone.dcf",
            Configurations =
            [
                new("/gone.dcf", null, "No such file."),
                new("/device.eds", null),
                new("/other.dcf", rated.Compatibility, IsOfOtherDevice: true),
                new("/open.dcf", rated.Compatibility, HasUnsavedChanges: true),
            ],
        };

        string text = ComparisonReportFormats.Render(rated, format);

        text.Should().Contain("For gone.dcf: Not rated: No such file. The left file is the one in use");
        text.Should().Contain("Not rated: the file does not hold the configuration of a node.");
        text.Should().Contain("1 editorial. The configuration is of another vendor or product than the left file.");
        text.Should().Contain("/open.dcf (with unsaved changes)");
    }

    [Fact]
    public void A_rated_HTML_report_has_the_two_columns()
    {
        string html = ComparisonReportFormats.Render(Rated(ChangeOneOfEach), ReportFormat.Html);

        html.Should().Contain("<th>Rating</th><th>Why</th>").And.Contain("<td>Breaking</td><td class=\"message\">Object or sub-object removed.");
        html.Should().Contain("<td>To review</td>").And.Contain("Not compatible: 1 breaking");
    }

    [Theory]
    [InlineData(true, "Review needed: 0 breaking, 1 to review")]
    [InlineData(false, "Compatible: 0 breaking, 0 to review")]
    public void The_verdict_counts_what_the_filter_leaves_out(bool changeDefault, string expected)
    {
        ComparisonReport report = Rated(
            d => d.ObjectDictionary.Objects[0x1017].DefaultValue = changeDefault ? "777" : d.ObjectDictionary.Objects[0x1017].DefaultValue,
            new ComparisonFilter(Values: false));

        ComparisonReportFormats.Render(report, ReportFormat.Markdown).Should().Contain(expected);
    }

    [Fact]
    public void The_PDF_says_the_same()
    {
        ComparisonReport rated = Rated(ChangeOneOfEach);
        ComparisonReport[] reports =
        [
            Sample(entries: Entries), Sample(), Sample(new ComparisonFilter(Values: false), DeviceDescriptionFormat.Xdc, Entries),
            rated, rated with { RatedFor = "/line_1/machine.dcf", Configurations = [new("/line_1/machine.dcf", rated.Compatibility!), new("/gone.dcf", null, "No such file.")] },
        ];

        reports.Should().AllSatisfy(r => ComparisonReportFormats.Document(r).ShouldSayWhat(ComparisonReportFormats.Render(r, ReportFormat.Markdown)));
    }
}
