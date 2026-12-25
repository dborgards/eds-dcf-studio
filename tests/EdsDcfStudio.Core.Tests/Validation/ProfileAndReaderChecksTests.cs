using EdsDcfNet;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Validation;

public sealed class ProfileAndReaderChecksTests
{
    private static readonly SourceValidationOptions ProfileOnly = new(CheckProfile: true);
    private static readonly SourceValidationOptions ReaderOnly = new(IncludeReaderDiagnostics: true);

    private readonly DeviceDocumentService _service = new();

    private (DeviceDocument Document, string Text) Template(string id)
    {
        DeviceDocument document = _service.CreateFromTemplate(
            DeviceTemplates.All.Single(t => t.Id == id),
            new NewDeviceOptions("Vendor", "Product"));
        return (document, _service.GetSourceText(document)!);
    }

    // The document and its text, both with another device type in object 1000h.
    private (DeviceDocument Document, string Text) WithDeviceType(string id, string from, string to)
    {
        (DeviceDocument document, string text) = Template(id);
        document.ObjectDictionary.Objects[0x1000].DefaultValue = to;
        return (document, ChangeFirstAfter(text, "[1000]", $"DefaultValue={from}", $"DefaultValue={to}"));
    }

    private static string ChangeFirstAfter(string text, string marker, string from, string to)
    {
        int start = text.IndexOf(marker, StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, $"the text must contain {marker}");
        int at = text.IndexOf(from, start, StringComparison.Ordinal);
        at.Should().BeGreaterThan(start, $"{from} must follow {marker}");
        return string.Concat(text.AsSpan(0, at), to, text.AsSpan(at + from.Length));
    }

    [Theory]
    [InlineData("cia401")]
    [InlineData("cia401-analogue")]
    [InlineData("cia402")]
    [InlineData("cia402-velocity")]
    [InlineData("cia402-torque")]
    [InlineData("cia404")]
    [InlineData("cia406")]
    [InlineData("cia408")]
    [InlineData("cia408-pressure")]
    public void A_template_of_a_supported_profile_passes_the_profile_rules(string id)
    {
        (DeviceDocument document, string text) = Template(id);

        _service.ValidateSource(document, text, ProfileOnly)
            .Should().NotContain(i => FindingOrigins.OfRaw(i.Code) == FindingOrigin.Profile);
    }

    // Every check there is, and only what the user has to say is left: the order code and the vendor-ID.
    [Theory]
    [InlineData("cia401-analogue")]
    [InlineData("cia402-velocity")]
    [InlineData("cia402-torque")]
    [InlineData("cia404")]
    [InlineData("cia406")]
    [InlineData("cia408-pressure")]
    public void The_measuring_device_the_encoder_and_the_variants_have_no_finding_but_the_order_code_and_the_vendor_ID(string id)
    {
        (DeviceDocument document, string text) = Template(id);

        _service.ValidateSource(document, text, SourceValidationOptions.All)
            .Select(i => (i.Code, i.Key)).Should().BeEquivalentTo([("MND002", "OrderCode"), ("MND006", "VendorNumber")]);
    }

    [Theory]
    [InlineData(0u, true)]
    [InlineData(0x2E1u, false)]
    public void A_new_device_has_a_warning_until_it_has_a_vendor_ID(uint vendorNumber, bool warns)
    {
        DeviceDocument device = _service.CreateFromTemplate(
            DeviceTemplates.Generic, new NewDeviceOptions("Test Vendor", "Test Device", "TD-1") { VendorNumber = vendorNumber });

        IReadOnlyList<DocumentFinding> findings = DocumentChecker.Check(device, _service, SourceValidationOptions.All).Findings;

        findings.Select(f => (f.Code, f.IsError)).Should().Equal(warns ? [("MND006", false)] : []);
    }

    [Theory]
    [InlineData("0x00000000")]
    [InlineData("0x0002019A")]
    public void A_profile_without_rule_set_yields_no_finding_at_all(string deviceType)
    {
        (DeviceDocument document, string text) = WithDeviceType("cia402", "0x00020192", deviceType);

        _service.ValidateSource(document, text, SourceValidationOptions.All)
            .Should().NotContain(i => i.Code == "PRF004", "the library's 'not checked' note is the panel's chip, not a finding");
    }

    [Theory]
    [InlineData("$NODEID+0x790", "COB001", "COB001.identifier-too-long", true)]
    [InlineData("$NODEID+0x600", "COB002", "COB002.restricted-identifier", false)]
    [InlineData("$NODEID+0x180", "COB003", "COB003.identifier-repeated", false)]
    public void A_COB_ID_with_a_CAN_ID_that_does_not_work_is_a_finding_at_its_value(string cobId, string code, string cause, bool isError)
    {
        (DeviceDocument document, string text) = Template("cia406");
        string changed = ChangeFirstAfter(text, "[1801sub1]", "DefaultValue=$NODEID+0x280", $"DefaultValue={cobId}");

        IniValidationIssue finding = _service.ValidateSource(document, changed, SourceValidationOptions.BaseRules)
            .Should().ContainSingle(i => i.Code == code).Subject;

        finding.Section.Should().Be("1801sub1");
        finding.Key.Should().Be("DefaultValue");
        finding.Cause.Should().Be(cause);
        (finding.Severity == IniValidationSeverity.Error).Should().Be(isError);
        FindingOrigins.OfRaw(finding.Code).Should().Be(FindingOrigin.Text);
    }

    [Fact]
    public void A_wrong_attribute_in_a_profile_object_is_a_profile_finding_with_its_line()
    {
        (DeviceDocument document, string text) = Template("cia401");
        string broken = ChangeFirstAfter(text, "[6000sub1]", "AccessType=ro", "AccessType=wo");

        IReadOnlyList<IniValidationIssue> issues = _service.ValidateSource(document, broken, ProfileOnly);

        IniValidationIssue finding = issues.Should().ContainSingle(i => FindingOrigins.OfRaw(i.Code) == FindingOrigin.Profile).Subject;
        finding.Code.Should().Be("PRF002");
        finding.Line.Should().BeGreaterThan(0);
        RuleCatalog.TryGet(finding.Code, out _).Should().BeTrue();
    }

    [Fact]
    public void A_missing_profile_object_is_a_profile_finding()
    {
        (DeviceDocument document, string text) = Template("cia401");
        string broken = text.Replace("[6000]", "[6010]", StringComparison.Ordinal).Replace("[6000sub", "[6010sub", StringComparison.Ordinal);

        _service.ValidateSource(document, broken, ProfileOnly)
            .Should().Contain(i => i.Code == "PRF001");
    }

    [Fact]
    public void A_finding_of_the_text_carries_the_library_s_cause()
    {
        // The CiA 408 template with the resolution bits of its device type cleared.
        (DeviceDocument document, string text) = WithDeviceType("cia408", "0x20800198", "0x00800198");

        IReadOnlyList<IniValidationIssue> issues = _service.ValidateSource(document, text, ProfileOnly);
        IReadOnlyList<DocumentFinding> findings = DocumentFindings.Merge([], issues, map: null);

        findings.Should().ContainSingle(f => f.Code == "PRF004")
            .Which.Cause.Should().Be("PRF004.cia408-resolution-reserved");
        RuleCatalog.CausesOf("PRF004").Should().Contain("PRF004.cia408-resolution-reserved");
    }

    // The library names causes on model findings only in its write checks, so one of those is taken.
    [Fact]
    public void A_finding_of_the_model_carries_the_library_s_cause()
    {
        (DeviceDocument document, _) = Template("cia401");
        document.ObjectDictionary.Objects[0x1000].ParameterName = "Device\nType";

        Action write = () => CanOpenFile.Eds.WriteToString(document.DataSheet!, CanOpenWriteOptions.Validated);

        ModelValidationException refused = write.Should().Throw<ModelValidationException>().Which;
        DocumentFinding[] findings = [.. refused.Issues.Select(i => DocumentFinding.FromModel(i))];
        findings.Should().Contain(f => f.Cause != null)
            .And.OnlyContain(f => f.Cause == null || RuleCatalog.CausesOf(f.Code).Contains(f.Cause));
    }

    private static IniValidationIssue Raw(string code, int? line)
        => new(IniValidationSeverity.Warning, code, "x.eds", line, "1000", "DefaultValue", null, "message");

    [Theory]
    [InlineData("OBJ005", 12, true)]
    [InlineData("OBJ005", null, false)]
    [InlineData("LST005", null, false)]
    [InlineData("PRF001", null, true)]
    [InlineData("PRF001", 12, true)]
    [InlineData("INVALID_NODE_ID", null, true)]
    [InlineData("LIB002", null, true)]
    [InlineData("PRF004", 12, false)]
    [InlineData("PRF004", null, false)]
    public void Only_findings_with_a_line_survive_unless_they_are_profile_or_reader_findings(string code, int? line, bool kept)
        => DeviceDocumentService.IsWorthShowing(Raw(code, line), profileHasRules: false).Should().Be(kept);

    [Theory]
    [InlineData(12)]
    [InlineData(null)]
    public void What_a_checked_profile_could_not_check_stays(int? line)
        => DeviceDocumentService.IsWorthShowing(Raw("PRF004", line), profileHasRules: true).Should().BeTrue();

    [Fact]
    public void A_valve_with_an_unknown_control_mode_is_told_what_was_not_checked()
    {
        (DeviceDocument document, string text) = WithDeviceType("cia408", "0x20800198", "0x00000198");

        _service.ValidateSource(document, text, ProfileOnly)
            .Should().Contain(i => i.Code == "PRF004" && i.Line > 0, "CiA 408 is checked, and this is what the check could not decide");
    }

    [Fact]
    public async Task What_a_file_declares_is_what_the_reader_read_from_it()
    {
        // A header with a comment and a second, later device type: the reader decides what counts.
        string text = Template("cia408").Text;
        text = text.Replace("[1000]", "[1000] ; device type", StringComparison.Ordinal);
        text = ChangeFirstAfter(text, "[1000]", "DefaultValue=0x20800198", "DefaultValue=0x0002019A\nDefaultValue=0x00000198");
        string path = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.eds");
        try
        {
            await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
            DeviceDocument document = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

            DeviceProfiles.GetDeviceProfile(document).Should().Be(408);
            _service.ValidateSource(document, _service.GetSourceText(document)!, ProfileOnly)
                .Should().Contain(i => i.Code == "PRF004", "the profile the reader found is checked, so its notes stay");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_device_type_that_is_no_number_yields_no_profile_finding_and_no_note()
    {
        (DeviceDocument document, string text) = Template("cia401");
        document.ObjectDictionary.Objects[0x1000].DefaultValue = "zz0x00010191";
        string broken = ChangeFirstAfter(text, "[1000]", "DefaultValue=", "DefaultValue=zz");

        _service.ValidateSource(document, broken, ProfileOnly).Should().NotContain(i => FindingOrigins.OfRaw(i.Code) == FindingOrigin.Profile);
        _service.ValidateSource(document, broken).Should().OnlyContain(i => i.Line > 0);
    }

    [Fact]
    public async Task A_value_the_reader_tolerated_is_a_reader_diagnostic_at_its_line()
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.SampleDcf, TestContext.Current.CancellationToken);
        string text = document.SourceText!.Replace("NodeID=5", "NodeID=300", StringComparison.Ordinal);

        IReadOnlyList<IniValidationIssue> issues = _service.ValidateSource(document, text, ReaderOnly);

        IniValidationIssue diagnostic = issues.Should().ContainSingle(i => i.Code == "INVALID_NODE_ID").Subject;
        diagnostic.Severity.Should().Be(IniValidationSeverity.Warning, "the reader's warnings stay warnings");
        diagnostic.Line.Should().BeGreaterThan(0);
        FindingOrigins.OfRaw(diagnostic.Code).Should().Be(FindingOrigin.Reader);
        RuleCatalog.TryGet(diagnostic.Code, out _).Should().BeTrue();
    }

    [Fact]
    public async Task With_the_options_off_neither_profile_findings_nor_reader_diagnostics_appear()
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.SampleDcf, TestContext.Current.CancellationToken);
        string text = document.SourceText!.Replace("NodeID=5", "NodeID=300", StringComparison.Ordinal);
        (DeviceDocument device, string broken) = Template("cia401");
        broken = ChangeFirstAfter(broken, "[6000sub1]", "AccessType=ro", "AccessType=wo");

        _service.ValidateSource(document, text).Should().NotContain(i => i.Code == "INVALID_NODE_ID");
        _service.ValidateSource(document, text, ProfileOnly).Should().NotContain(i => i.Code == "INVALID_NODE_ID");
        _service.ValidateSource(device, broken).Should().NotContain(i => i.Code == "PRF002");
        _service.ValidateSource(device, broken, ReaderOnly).Should().NotContain(i => i.Code == "PRF002");
        _service.ValidateSource(device, broken, SourceValidationOptions.All).Should().Contain(i => i.Code == "PRF002");
    }

    [Fact]
    public void Xdd_and_xdc_yield_nothing_whatever_the_options()
    {
        DeviceDocument document = _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia401"), new NewDeviceOptions("Vendor", "Product"));
        DeviceDocument xml = DeviceDocument.ForDataSheet(Path.Join(Path.GetTempPath(), "x.xdd"), DeviceDescriptionFormat.Xdd, document.DataSheet!);

        _service.ValidateSource(xml, "<root/>", SourceValidationOptions.All).Should().BeEmpty();
    }

    [Theory]
    [InlineData("PRF001", FindingOrigin.Profile)]
    [InlineData("prf004", FindingOrigin.Profile)]
    [InlineData("INVALID_NODE_ID", FindingOrigin.Reader)]
    [InlineData("INI_DUPLICATE_KEY", FindingOrigin.Reader)]
    [InlineData("LIB001", FindingOrigin.Reader)]
    [InlineData("LIB002", FindingOrigin.Reader)]
    [InlineData("OBJ005", FindingOrigin.Text)]
    [InlineData("INI003", FindingOrigin.Text)]
    [InlineData(null, FindingOrigin.Text)]
    public void The_origin_of_a_raw_finding_follows_from_its_code(string? code, FindingOrigin expected)
        => FindingOrigins.OfRaw(code).Should().Be(expected);

    [Theory]
    [InlineData("cia301", null)]
    [InlineData("cia401", 401)]
    [InlineData("cia402", 402)]
    [InlineData("cia404", 404)]
    [InlineData("cia406", 406)]
    [InlineData("cia408", 408)]
    public void The_profile_of_a_document_is_the_low_word_of_its_device_type(string id, int? expected)
        => DeviceProfiles.GetDeviceProfile(Template(id).Document).Should().Be(expected is { } n ? (ushort)n : null);

    [Fact]
    public async Task A_document_without_a_profile_has_none()
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);

        DeviceProfiles.GetDeviceProfile(document).Should().BeNull("sample-device.eds has device type 0");
    }

    [Fact]
    public void Only_the_profiles_with_a_rule_set_in_the_library_count_as_checked()
    {
        DeviceProfiles.Checked.Should().Equal(401, 402, 404, 406, 408);
        DeviceProfiles.IsChecked(410).Should().BeFalse();
    }

    // The library does not publish which profiles it has rules for; it says "no implemented rule
    // set" (PRF004) for the others. This fails when a new version of it adds or drops a profile,
    // which is the moment to update DeviceProfiles.Checked.
    [Theory]
    [InlineData(401)]
    [InlineData(402)]
    [InlineData(404)]
    [InlineData(405)]
    [InlineData(406)]
    [InlineData(408)]
    [InlineData(410)]
    [InlineData(412)]
    [InlineData(416)]
    [InlineData(417)]
    [InlineData(418)]
    [InlineData(420)]
    [InlineData(443)]
    [InlineData(454)]
    public void The_list_of_checked_profiles_matches_what_the_library_checks(int profile)
    {
        string text = ChangeFirstAfter(Template("cia402").Text, "[1000]", "DefaultValue=0x00020192", $"DefaultValue=0x{profile:X8}");

        // PRF004 also names what a checked profile could not decide; "no implemented" is the note meant here.
        bool noRuleSet = CanOpenIniValidator
            .ValidateString(text, CanOpenIniFormat.Eds, "profile.eds", new CanOpenIniValidationOptions { IncludeProfileValidation = true }, TestContext.Current.CancellationToken)
            .Any(i => i.Code == "PRF004" && i.Message.Contains("no implemented", StringComparison.OrdinalIgnoreCase));

        DeviceProfiles.IsChecked((ushort)profile).Should().Be(!noRuleSet);
    }
}
