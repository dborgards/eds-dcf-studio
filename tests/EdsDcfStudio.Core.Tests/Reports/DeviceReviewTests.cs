using System.Globalization;
using System.Text.Json;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class DeviceReviewTests
{
    private static DeviceDocument Sample()
    {
        DeviceConfigurationFile model = new();
        model.DeviceCommissioning.NodeId = 5;
        model.DeviceInfo.ProductNumber = 42;
        var document = DeviceDocument.ForNewConfiguration("sample.dcf", model);
        Set(document, 0x1018, 2, "0x100", "42");
        Set(document, 0x1018, 3, "0xFF");
        Set(document, 0x1018, 4, "0x01");
        Set(document, 0x1800, 1, "$NODEID+0x180");
        Set(document, 0x1400, 1, "0x185");
        Set(document, 0x1801, 1, "0x80000185");
        Set(document, 0x1802, 1, "0x20000185");
        Set(document, 0x1A00, 0, "2");
        Set(document, 0x1A00, 1, "0x20000020");
        Set(document, 0x1A00, 2, "0x20010020");
        return document;
    }

    private static void Set(DeviceDocument document, ushort index, byte sub, string raw, string? configured = null)
    {
        var objects = document.ObjectDictionary.Objects;
        if (!objects.TryGetValue(index, out var item))
        {
            item = new CanOpenObject { Index = index };
            objects.Add(index, item);
        }

        item.SubObjects[sub] = new CanOpenSubObject { SubIndex = sub, DefaultValue = raw, ParameterValue = configured };
    }

    private static DeviceReview Review(DeviceDocument doc)
        => new(doc, ValidationReport.Create(doc, null, [], "1.4.0", DateTimeOffset.UnixEpoch), false, null);

    [Fact]
    public void Identity_distinguishes_missing_configured_mismatch_and_serial()
    {
        var doc = Sample();
        Review(doc).Analysis.Identity.Select(i => i.Status).Should().Equal(Assessment.Missing, Assessment.Match,
            Assessment.Mismatch, Assessment.Unchecked);
        Set(doc, 0x1018, 1, "bad");
        Review(doc).Analysis.Identity[0].Status.Should().Be(Assessment.Unresolved);
    }

    [Fact]
    public void Editing_preserves_omitted_identity_keys_and_honours_explicit_values()
    {
        var doc = DeviceDocument.ForConfiguration("drive.dcf", DeviceDescriptionFormat.Dcf, new DeviceConfigurationFile(),
            "[DeviceInfo]\nProductNumber=0\nRevisionNumber=5\n");
        doc.DeviceInfo.RevisionNumber = 5;
        Set(doc, 0x1018, 1, "7");
        Set(doc, 0x1018, 2, "0");
        Set(doc, 0x1018, 3, "5");
        var before = Review(doc).Analysis.Identity;
        var validation = ValidationReport.Create(doc, null, [], "1.4.0", DateTimeOffset.UnixEpoch);
        doc.DeviceInfo.ProductName = "Drive";
        var edited = new DeviceAnalysis(doc, validation, modified: true);
        edited.Identity.Should().Equal(before);
        edited.Identity[0].Header.Should().BeNull();
        edited.Identity[1].Status.Should().Be(Assessment.Match);

        doc.DeviceInfo.VendorNumber = 7;
        doc.DeviceInfo.RevisionNumber = 0;
        var changed = new DeviceAnalysis(doc, validation, modified: true);
        changed.Identity[0].Status.Should().Be(Assessment.Match);
        changed.Identity[2].Status.Should().Be(Assessment.Mismatch);
    }

    [Fact]
    public void Srdo_distinguishes_absent_and_unreadable_identifiers_unless_disabled()
    {
        var doc = Sample();
        Set(doc, 0x1301, 1, "1");
        Set(doc, 0x1301, 6, "bad");
        var rows = Review(doc).Analysis.Assignments.Where(a => a.Service == "SRDO");
        rows.Single(a => a.SubIndex == 5).Status.Should().Be(Assessment.Missing);
        rows.Single(a => a.SubIndex == 6).Status.Should().Be(Assessment.Unresolved);
        Set(doc, 0x1301, 1, "0");
        Review(doc).Analysis.Assignments.Where(a => a.Service == "SRDO").Should().OnlyContain(a => a.Status == Assessment.Disabled);
    }

    [Fact]
    public void Only_active_producers_compete_within_a_frame_format()
    {
        var doc = Sample();
        var rows = Review(doc).Analysis.Assignments;
        rows.Should().HaveCount(4);
        rows.Should().NotContain(a => a.Status == Assessment.Conflict);
        rows.Single(a => a.Index == 0x1801).Status.Should().Be(Assessment.Disabled);
        rows.Single(a => a.Extended).CanId.Should().Be("0x00000185");
        Set(doc, 0x1801, 1, "0x80000185", "0x185");
        Review(doc).Analysis.Assignments.Count(a => a.Status == Assessment.Conflict).Should().Be(2);
        Set(doc, 0x1301, 1, "1");
        Set(doc, 0x1301, 5, "0x101");
        Set(doc, 0x1301, 6, "0x102");
        Review(doc).Analysis.Assignments.Count(a => a.Service == "SRDO" && a.Direction == "TX").Should().Be(2);
    }

    [Theory]
    [InlineData("$NODEID+0x80000300", Assessment.Disabled, "disabled")]
    [InlineData("$NODEID+0x300", Assessment.Unresolved, "unresolved")]
    [InlineData("$NODEID+0xFFFFFFFE", Assessment.Unresolved, "unresolved")]
    [InlineData("bad", Assessment.Unresolved, "unresolved")]
    public void Unassigned_node_keeps_known_disable_flags_without_allocating_an_identifier(string raw, Assessment status, string exported)
    {
        var doc = DeviceDocument.ForNewDataSheet("drive.eds", new ElectronicDataSheet());
        Set(doc, 0x1401, 1, raw);
        var review = Review(doc);
        var row = review.Analysis.Assignments.Single();
        row.Status.Should().Be(status);
        row.Identifier.Should().BeNull();
        review.Analysis.Pdos.Single().Pdo.CobId!.IsSwitchedOff.Should().Be(status == Assessment.Disabled);

        using var table = JsonDocument.Parse(review.Render(ReviewExport.Identifiers, ReportFormat.Json));
        var entry = table.RootElement.GetProperty("assignments")[0];
        entry.GetProperty("status").GetString().Should().Be(exported);
        entry.TryGetProperty("identifier", out _).Should().BeFalse();
    }

    [Fact]
    public void A_formula_that_overflows_for_the_configured_node_does_not_inherit_the_flags_of_node_one()
    {
        var doc = Sample();
        Set(doc, 0x1400, 1, "$NODEID+0xFFFFFFFE");
        var review = Review(doc);
        var row = review.Analysis.Assignments.Single(a => a.Index == 0x1400);
        row.Status.Should().Be(Assessment.Unresolved);
        row.Identifier.Should().BeNull();
        review.Analysis.Pdos.Single(p => p.Pdo.CommunicationIndex == 0x1400).Pdo.CobId!.IsSwitchedOff.Should().BeFalse();
    }

    [Theory]
    [InlineData("$NODEID+0x3FFFFFFE", Assessment.Unresolved)]
    [InlineData("$NODEID+0x3FFFFF81", Assessment.Unresolved)]
    [InlineData("$NODEID+0x100", Assessment.Disabled)]
    public void Time_must_be_disabled_for_every_legal_node_before_the_report_can_mark_it_disabled(string raw, Assessment expected)
    {
        var doc = DeviceDocument.ForNewDataSheet("clock.eds", new ElectronicDataSheet());
        doc.ObjectDictionary.Objects[0x1012] = new CanOpenObject { Index = 0x1012, DefaultValue = raw };
        var row = Review(doc).Analysis.Assignments.Single();
        row.Identifier.Should().BeNull();
        row.Status.Should().Be(expected);
    }

    [Fact]
    public void A_full_mapping_and_an_overflow_have_different_outcomes()
    {
        var doc = Sample();
        var full = Review(doc).Analysis.Pdos.Single(p => p.Index == 0x1A00);
        full.Percent.Should().Be(100);
        full.Remaining.Should().Be(0);
        full.Status.Should().Be(Assessment.Active);
        Set(doc, 0x1A00, 0, "3");
        Set(doc, 0x1A00, 3, "0x20020010");
        var overflow = Review(doc).Analysis.Pdos.Single(p => p.Index == 0x1A00);
        overflow.Percent.Should().Be(125);
        overflow.Remaining.Should().Be(-16);
        overflow.Status.Should().Be(Assessment.Invalid);
        Set(doc, 0x1A00, 0, "0");
        Review(doc).Analysis.Pdos.Single(p => p.Index == 0x1A00).Status.Should().Be(Assessment.Disabled);
    }

    [Fact]
    public void Archive_preserves_expressions_and_csv_escapes_spreadsheet_formulas()
    {
        var doc = Sample();
        Set(doc, 0x1803, 1, "=1+2");
        var review = Review(doc);
        using var snapshot = JsonDocument.Parse(review.Render(ReviewExport.Archive, ReportFormat.Json));
        snapshot.RootElement.GetProperty("unsaved").GetBoolean().Should().BeTrue();
        snapshot.RootElement.GetProperty("objects").GetArrayLength().Should().BeGreaterThan(3);
        using var table = JsonDocument.Parse(review.Render(ReviewExport.Identifiers, ReportFormat.Json));
        table.RootElement.GetProperty("assignments").EnumerateArray().Should().Contain(a => a.GetProperty("raw").GetString() == "$NODEID+0x180");
        review.Render(ReviewExport.Identifiers, ReportFormat.Csv).Should().Contain("'=1+2").And.Contain("0x185");
    }

    [Fact]
    public void Supplier_review_never_passes_missing_evidence_and_includes_traceable_errors()
    {
        var doc = Sample();
        var review = Review(doc);
        review.Decision.Should().Be("Rework required");
        review.Document(ReviewExport.Supplier).Title.Should().Be("Supplier Acceptance Report");
        review.Render(ReviewExport.Supplier, ReportFormat.Markdown).Should().Contain("0x1000").And.Contain("Unsaved model");
        foreach (ushort index in new ushort[] { 0x1000, 0x1001 })
        {
            doc.ObjectDictionary.Objects[index] = new CanOpenObject { Index = index };
        }

        Set(doc, 0x1018, 3, "0");
        Review(doc).Decision.Should().StartWith("Incomplete");
        var finding = ReportFinding.Create(ReportSeverity.Error, "PDO001", "Missing <target>", "0x1A00", 42, FindingOrigin.Text);
        var validation = ValidationReport.Create(doc, null, [finding], "1.4.0", DateTimeOffset.UnixEpoch);
        var result = new DeviceReview(doc, validation, false, null);
        result.Decision.Should().Be("Rework required");
        result.Render(ReviewExport.Device, ReportFormat.Html).Should().Contain("&lt;target&gt;").And.Contain("PDO001");
        result.Document(ReviewExport.Supplier).ShouldSayWhat(result.Render(ReviewExport.Supplier, ReportFormat.Markdown));
    }

    // What the application does for a file that is opened: every check on, the catalogue as shipped.
    private static async Task<DeviceReview> ReviewOfFileAsync(string text, string name = "device.eds")
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Join(folder.FullName, name);
            await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
            var service = new DeviceDocumentService();
            DeviceDocument doc = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            SourceValidationOptions options = SourceValidationOptions.All;
            ValidationReport validation = DocumentChecker.CreateReport(doc, service, options, "1.6.0", DateTimeOffset.UnixEpoch);
            TargetMatrix? targets = doc.Format.IsIni()
                ? TargetMatrix.Create(doc, false, "1.6.0", DateTimeOffset.UnixEpoch, f => f.Code)
                : null;
            return new DeviceReview(doc, validation, false, targets);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // With PDOs, whose COB-IDs are formulas as in most EDS files.
    private static string Template(uint revision) => DeviceTemplates.All.Single(t => t.Id == "cia402").ReadContent().ReplaceLineEndings("\n")
        .Replace("RevisionNumber=0x00000000", $"RevisionNumber={revision}", StringComparison.Ordinal)
        .Replace("VendorNumber=0x00000000", "VendorNumber=1", StringComparison.Ordinal)
        .Replace("OrderCode=\n", "OrderCode=A-1\n", StringComparison.Ordinal)
        .Replace("ParameterName=Vendor-ID\nObjectType=0x7\nDataType=0x0007\nAccessType=ro\nDefaultValue=0x00000000", "ParameterName=Vendor-ID\nObjectType=0x7\nDataType=0x0007\nAccessType=ro\nDefaultValue=1", StringComparison.Ordinal);

    [Fact]
    public async Task A_file_without_findings_passes_with_the_shipped_catalogue()
    {
        DeviceReview review = await ReviewOfFileAsync(Template(0));

        review.Decision.Should().Be("Passed within checked scope");
        review.Render(ReviewExport.Supplier, ReportFormat.Markdown).Should().Contain("- **Import into target systems:** ");
    }

    // The template with one SRDO, whose signature is that of a published example and not its own.
    private static string TemplateWithSrdo(string direction = "1", string? signature = "0x5609", string cycle = "25")
    {
        string template = Template(0);
        template.Should().Contain("SupportedObjects=13\n");
        return template.Replace("SupportedObjects=13\n", "SupportedObjects=16\n14=0x1301\n15=0x1381\n16=0x13FF\n", StringComparison.Ordinal)
            + Record("1301", 9, "5:ro:6", $"5:rw:{direction}", $"6:rw:{cycle}", "5:rw:20", "5:ro:254", "7:rw:0x101", "7:rw:0x102")
            + Record("1381", 9, "5:rw:4", "7:rw:0x60410010", "7:rw:0x60400010", "7:rw:0x60610008", "7:rw:0x60600008")
            + Record("13FF", 8, "5:ro:1", $"6:rw:{signature}");

        static string Record(string index, int type, params string[] entries)
            => $"\n[{index}]\nParameterName=Safety {index}\nObjectType={type}\nSubNumber={entries.Length}\n" + string.Concat(entries.Select((entry, sub) =>
            {
                string[] parts = entry.Split(':');
                return $"\n[{index}sub{sub}]\nParameterName=Entry {sub}\nObjectType=7\nDataType={parts[0]}\nAccessType={parts[1]}\nDefaultValue={parts[2]}\nPDOMapping=0\n";
            }));
    }

    [Theory]
    [InlineData("1", "0x5609", "25", "Review required", "differs")]
    [InlineData("1", "0xF8EC", "25", "Passed within checked scope", "matches")]
    [InlineData("1", "", "25", "Passed within checked scope", "not stored")]
    [InlineData("0", "0x5609", "25", "Passed within checked scope", "differs")] // nobody uses it
    [InlineData("1", "0x5609", "", "Passed within checked scope", "cannot be calculated")]
    public async Task A_signature_that_does_not_fit_its_SRDO_requires_a_review(string direction, string signature, string cycle, string decision, string result)
    {
        DeviceReview review = await ReviewOfFileAsync(TemplateWithSrdo(direction, signature, cycle));

        review.Decision.Should().Be(decision);
        foreach (ReviewExport export in new[] { ReviewExport.Device, ReviewExport.Supplier })
        {
            review.Document(export).Sections.Single(s => s.Title == "SRDO signatures").Rows.Should().ContainSingle()
                .Which.Should().Contain("0x13FF:01").And.EndWith(result);
            review.Render(export, ReportFormat.Markdown).Should().Contain($"| SRDO signatures | {result}: 1 |");
            review.Render(export, ReportFormat.Html).Should().Contain("SRDO signatures");
        }
    }

    // An XML file can hold a stored signature that is no number without any other finding. An SRDO in use whose
    // signature cannot be read is not checked, so the file does not pass.
    [Theory]
    [InlineData("garbage", "Review required", "stored value is no number")]
    [InlineData("0xF8EC", "Passed within checked scope", "matches")]
    public async Task A_signature_that_cannot_be_read_requires_a_review(string signature, string decision, string result)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        try
        {
            string eds = Path.Join(folder.FullName, "device.eds"), xdd = Path.Join(folder.FullName, "device.xdd");
            await File.WriteAllTextAsync(eds, TemplateWithSrdo(signature: "0xF8EC"), TestContext.Current.CancellationToken);
            var service = new DeviceDocumentService();
            DeviceDocument converted = service.Convert(await service.OpenAsync(eds, TestContext.Current.CancellationToken)).Document;
            (converted.DeviceInfo.VendorNumber, converted.DeviceInfo.ProductNumber, converted.DeviceInfo.RevisionNumber) = (1, 2, 3);
            foreach (byte sub in new byte[] { 1, 2, 3 })
            {
                converted.ObjectDictionary.Objects[0x1018].SubObjects[sub].DefaultValue = sub.ToString(CultureInfo.InvariantCulture);
            }

            converted.ObjectDictionary.Objects[0x13FF].SubObjects[1].DefaultValue = signature;
            await service.SaveAsync(converted, xdd, TestContext.Current.CancellationToken);

            DeviceReview review = await ReviewOfFileAsync(await File.ReadAllTextAsync(xdd, TestContext.Current.CancellationToken), "device.xdd");

            review.Decision.Should().Be(decision);
            review.Document(ReviewExport.Supplier).Sections.Single(s => s.Title == "SRDO signatures").Rows.Should().ContainSingle().Which.Should().EndWith(result);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Without_SRDOs_there_is_no_table_of_signatures()
    {
        DeviceReview review = await ReviewOfFileAsync(Template(0));

        review.Document(ReviewExport.Supplier).Sections.Should().NotContain(s => s.Title == "SRDO signatures");
        review.Render(ReviewExport.Supplier, ReportFormat.Markdown).Should().Contain("| SRDO signatures | No SRDOs |");
    }

    [Fact]
    public async Task A_contradicting_identity_needs_rework()
        => (await ReviewOfFileAsync(Template(9))).Decision.Should().Be("Rework required");

    // The library reads what is absent or no number, such as "V1.02", as zero.
    [Fact]
    public async Task An_XDD_that_does_not_say_its_identity_in_numbers_does_not_contradict_the_object()
    {
        DeviceDocument doc = await new DeviceDocumentService().OpenAsync(TestFiles.PathOf("convert-device.xdd"), TestContext.Current.CancellationToken);
        doc.DeviceInfo.RevisionNumber = 0;
        Set(doc, 0x1018, 3, "0x00010002");

        Review(doc).Analysis.Identity[2].Status.Should().Be(Assessment.Missing);
        doc.DeviceInfo.RevisionNumber = 9;
        Review(doc).Analysis.Identity[2].Status.Should().Be(Assessment.Mismatch);
    }

    // A zero in the object agrees with a zero in the file, but not with no number at all.
    [Theory]
    [InlineData("<co:productID>0x00000000</co:productID>", 2, Assessment.Match)]
    [InlineData("", 2, Assessment.Missing)]
    [InlineData("<co:productID></co:productID>", 2, Assessment.Missing)]
    [InlineData("<co:productID>0x00000000</co:productID><co:version versionType=\"FW\">0</co:version>", 3, Assessment.Match)]
    [InlineData("<co:productID>0x00000000</co:productID><co:version versionType=\"FW\">V1.02</co:version>", 3, Assessment.Missing)]
    [InlineData("<co:productID>0x00000000</co:productID><co:version versionType=\"FW\">4294967295</co:version>", 3, Assessment.Mismatch)]
    [InlineData("<co:productID>0x00000000</co:productID><co:version versionType=\"FW\">4294967296</co:version>", 3, Assessment.Missing)]
    [InlineData("<co:productID>0x00000000</co:productID>", 3, Assessment.Missing)]
    public void An_XDD_states_a_zero_or_no_number(string stated, int sub, Assessment expected)
    {
        string text = File.ReadAllText(TestFiles.PathOf("convert-device.xdd")).Replace("<co:productID>0x00000002</co:productID>", stated, StringComparison.Ordinal);
        DeviceDocument doc = DeviceDocument.ForDataSheet("device.xdd", DeviceDescriptionFormat.Xdd, CanOpenFile.Xdd.ReadString(text), text);
        Set(doc, 0x1018, (byte)sub, "0x00000000");

        DeviceReview review = Review(doc);

        review.Analysis.Identity[sub - 1].Status.Should().Be(expected);
        if (expected == Assessment.Missing)
        {
            review.Decision.Should().NotStartWith("Passed");
        }
    }

    // What has no frame is nothing to call active.
    [Theory]
    [InlineData("0x60410010", null, Assessment.Active, "Active")]
    [InlineData("0x60410000", null, Assessment.Invalid, "Invalid")]
    [InlineData("0x60410000", "0x80000181", Assessment.Invalid, "Invalid, switched off")]
    [InlineData("0x60410010", "0x80000181", Assessment.Disabled, "Disabled")]
    public void A_mapping_without_a_frame_is_invalid(string entry, string? cobId, Assessment status, string text)
    {
        var doc = DeviceDocument.ForNewDataSheet("drive.eds", CanOpenFile.Eds.ReadFile(TestFiles.PathOf("pdo-drive.eds")));
        doc.ObjectDictionary.Objects[0x1A00].SubObjects[1].DefaultValue = entry;
        doc.ObjectDictionary.Objects[0x1800].SubObjects[1].DefaultValue = cobId ?? doc.ObjectDictionary.Objects[0x1800].SubObjects[1].DefaultValue;

        PdoUsage usage = Review(doc).Analysis.Pdos.Single(p => p.Pdo.CommunicationIndex == 0x1800);

        usage.Status.Should().Be(status);
        usage.StatusText.Should().Be(text);
        PdoLayout.ReadAll(doc).Any(l => l.Pdo.CommunicationIndex == 0x1800).Should().Be(status != Assessment.Invalid);
        Review(doc).Render(ReviewExport.Device, ReportFormat.Markdown).Should().Contain($"| {text} |");

        // Without the communication parameter there is no COB-ID to be switched off.
        doc.ObjectDictionary.Objects.Remove(0x1800);
        doc.ObjectDictionary.Objects[0x1A00].SubObjects[1].DefaultValue = "0x60410000";
        Review(doc).Analysis.Pdos.Single(p => p.Pdo.MappingIndex == 0x1A00).StatusText.Should().Be("Invalid");
        doc.ObjectDictionary.Objects[0x1A00].SubObjects[0].DefaultValue = "200";
        Review(doc).Analysis.Pdos.Single(p => p.Pdo.MappingIndex == 0x1A00).Status.Should().Be(Assessment.Invalid);
    }
}
