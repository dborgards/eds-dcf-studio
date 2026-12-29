using EdsDcfNet;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ValidationOptionsTests
{
    /// <summary>Returns the raw findings it is given and remembers the options it was asked with.</summary>
    private sealed class Recording(IniValidationIssue[] raw) : IDeviceDocumentService
    {
        private readonly DeviceDocumentService _inner = new();

        public SourceValidationOptions? LastOptions { get; private set; }

        public Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default) => _inner.OpenAsync(filePath, cancellationToken);

        public DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options) => _inner.CreateFromTemplate(template, options);

        public DeviceDocument CreateConfiguration(DeviceDocument dataSheet, DcfOptions options) => _inner.CreateConfiguration(dataSheet, options);
        public ConversionResult Convert(DeviceDocument source) => _inner.Convert(source);


        public Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsync(document, filePath, cancellationToken);

        public Task<DeviceDocument?> SaveAsNewFileAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsNewFileAsync(document, filePath, cancellationToken);

        public IReadOnlyList<ValidationIssue> Validate(DeviceDocument document) => [];

        public string? GetSourceText(DeviceDocument document) => _inner.GetSourceText(document);

        public PendingText GetPendingText(DeviceDocument document) => _inner.GetPendingText(document);

        public DeviceDocument? ReadSavedState(DeviceDocument document) => _inner.ReadSavedState(document);

        public IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null)
        {
            LastOptions = options;
            return raw;
        }
    }

    // The options as the user's settings give them: the project configuration the checker adds is not part of them.
    private static SourceValidationOptions? WithoutRules(SourceValidationOptions? options) => options is null ? null : options with { Rules = null };

    private static DeviceDocument Template(string id)
        => new DeviceDocumentService().CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == id), new NewDeviceOptions("Vendor", "Product"));

    private static IniValidationIssue Raw(string code, int line = 20)
        => new(IniValidationSeverity.Warning, code, "x.eds", line, "6000", "AccessType", null, "raw message");

    [Fact]
    public void Both_options_are_on_without_stored_settings_and_are_stored_when_they_change()
    {
        var harness = new Harness();
        SettingsViewModel settings = harness.Settings;
        int raised = 0;
        settings.ValidationOptionsChanged += (_, _) => raised++;

        settings.CheckDeviceProfile.Should().BeTrue();
        settings.ShowReaderDiagnostics.Should().BeTrue();
        settings.ValidationOptions.Should().Be(SourceValidationOptions.All);

        settings.CheckDeviceProfile = false;

        raised.Should().Be(1);
        harness.Store.Current.CheckDeviceProfile.Should().BeFalse();
        harness.Store.Current.ShowReaderDiagnostics.Should().BeTrue();
        settings.ValidationOptions.Should().Be(new SourceValidationOptions(false, true, true));

        settings.ShowReaderDiagnostics = false;

        raised.Should().Be(2);
        harness.Store.Current.ShowReaderDiagnostics.Should().BeFalse();
    }

    [Fact]
    public void Stored_options_are_applied_at_start_and_changes_keep_the_other_settings()
    {
        var harness = new Harness(stored: new AppSettings { Language = "de", CheckDeviceProfile = false, ShowReaderDiagnostics = false, RecentFiles = ["/a.eds"] });

        harness.Settings.CheckDeviceProfile.Should().BeFalse();
        harness.Settings.ShowReaderDiagnostics.Should().BeFalse();
        harness.Store.Saves.Should().Be(0, "reading the settings writes nothing");

        harness.Settings.CheckDeviceProfile = true;

        harness.Store.Current.Should().Be(new AppSettings { Language = "de", CheckDeviceProfile = true, ShowReaderDiagnostics = false, RecentFiles = ["/a.eds"] });
    }

    [Fact]
    public async Task Changing_an_option_validates_the_open_documents_again()
    {
        string path = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.dcf");
        string text = (await File.ReadAllTextAsync(Harness.TestFile("sample-node.dcf"), TestContext.Current.CancellationToken)).Replace("NodeID=5", "NodeID=300", StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        try
        {
            var harness = new Harness();
            await harness.Main.OpenFileAsync(path);
            DocumentViewModel document = harness.Document;
            document.Issues.Should().Contain(i => i.Code == "INVALID_NODE_ID" && i.Origin == FindingOrigin.Reader);

            harness.Settings.ShowReaderDiagnostics = false;

            document.Issues.Should().NotContain(i => i.Code == "INVALID_NODE_ID");
            document.Issues.Should().Contain(i => i.Code == "DCF002", "the base rules stay");

            harness.Settings.ShowReaderDiagnostics = true;

            document.Issues.Should().Contain(i => i.Code == "INVALID_NODE_ID");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task A_document_opened_later_starts_with_the_current_options()
    {
        var harness = new Harness(stored: new AppSettings { ShowReaderDiagnostics = false });
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));

        harness.Document.ValidationOptions.Should().Be(new SourceValidationOptions(true, false, true));
        harness.Document.ValidationSettings.Should().BeSameAs(harness.Settings);
    }

    [Fact]
    public void The_options_reach_the_validation_and_a_change_asks_again()
    {
        var harness = new Harness();
        var service = new Recording([]);
        var document = new DocumentViewModel(Template("cia401"), service, harness.Localizer, harness.Clipboard, SourceValidationOptions.All);

        WithoutRules(service.LastOptions).Should().Be(SourceValidationOptions.All);

        document.ValidationOptions = new SourceValidationOptions(false, true);

        WithoutRules(service.LastOptions).Should().Be(new SourceValidationOptions(false, true));
    }

    [Fact]
    public void Without_options_the_validation_asks_for_the_base_rules_only()
    {
        var harness = new Harness();
        var service = new Recording([]);

        _ = new DocumentViewModel(Template("cia401"), service, harness.Localizer, harness.Clipboard);

        WithoutRules(service.LastOptions).Should().Be(SourceValidationOptions.BaseRules);
    }

    [Theory]
    [InlineData("cia401", "CiA 401", "Checked against device profile CiA 401", false)]
    [InlineData("cia408", "CiA 408", "Checked against device profile CiA 408", false)]
    [InlineData("cia402", "CiA 402", "Checked against device profile CiA 402", false)]
    [InlineData("cia404", "CiA 404", "Checked against device profile CiA 404", false)]
    [InlineData("cia406", "CiA 406", "Checked against device profile CiA 406", false)]
    [InlineData("cia410", "CiA 410", "Device profile CiA 410 is not checked: EdsDcfNet has no rules for it yet", true)]
    public void The_profile_chip_names_the_profile_and_says_whether_it_is_checked(string id, string text, string tooltip, bool muted)
    {
        var harness = new Harness();
        DeviceDocument device = Template(id == "cia410" ? "cia402" : id);
        if (id == "cia410")
        {
            // A profile the library has no rules for: an inclinometer's device type on the drive template.
            device.ObjectDictionary.Objects[0x1000].DefaultValue = "0x0002019A";
        }

        var document = new DocumentViewModel(device, new DeviceDocumentService(), harness.Localizer, harness.Clipboard, SourceValidationOptions.All);

        document.ShowProfileChip.Should().BeTrue();
        document.ProfileText.Should().Be(text);
        document.ProfileTooltip.Should().Be(tooltip);
        document.IsProfileUnchecked.Should().Be(muted);
    }

    [Fact]
    public async Task An_xml_file_has_a_chip_that_says_whether_the_rules_could_read_it()
    {
        var harness = new Harness();
        var service = new DeviceDocumentService();
        string path = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.xdd");
        try
        {
            await CanOpenFile.Xdd.WriteFileAsync(Template("cia401").DataSheet!, path, TestContext.Current.CancellationToken);
            DeviceDocument device = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            DeviceProfiles.GetDeviceProfile(device).Should().Be(401, "the file does declare a profile");

            var document = new DocumentViewModel(device, service, harness.Localizer, harness.Clipboard, SourceValidationOptions.All);

            (document.ShowProfileChip, document.ProfileText, document.IsProfileUnchecked).Should().Be((true, "CiA 401", false));
            document.ProfileTooltip.Should().Be("Checked against device profile CiA 401");

            device.ObjectDictionary.Objects[0x1000].ParameterName = "Device\ntype";
            document = new DocumentViewModel(device, service, harness.Localizer, harness.Clipboard, SourceValidationOptions.All);

            document.IsProfileUnchecked.Should().BeTrue();
            document.ProfileTooltip.Should().StartWith("Device profile CiA 401 is not checked: a text in the file contains a line break");
            document.CreateReport("1.0", DateTimeOffset.UnixEpoch).ProfileCheckRan.Should().BeFalse();
            document.ShowProfile = true;
            document.ProfileObjects!.Summary.Should().Contain("contains a line break");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_new_device_that_cannot_be_written_has_no_text_to_read_the_profile_objects_from()
    {
        var harness = new Harness();
        DeviceDocument device = Template("cia402");
        device.ObjectDictionary.Objects[0x1000].ParameterName = "Device\ntype";

        var document = new DocumentViewModel(device, new DeviceDocumentService(), harness.Localizer, harness.Clipboard, SourceValidationOptions.All) { ShowProfile = true };

        document.ProfileObjects!.Summary.Should().Contain("has no text to read them from");
        document.CreateReport("1.0", DateTimeOffset.UnixEpoch).ProfileStatus.Should().Be("CiA 402 (not checked)");
        DocumentChecker.CreateReport(device, new DeviceDocumentService(), SourceValidationOptions.All, "1.0", DateTimeOffset.UnixEpoch).ProfileStatus.Should().Be("CiA 402 (not checked)");
    }

    [Fact]
    public void There_is_no_chip_for_a_device_without_profile()
    {
        var harness = new Harness();
        var none = new DocumentViewModel(Ordered("cia301"), new DeviceDocumentService(), harness.Localizer, harness.Clipboard, SourceValidationOptions.All);

        none.ShowProfileChip.Should().BeFalse();
        none.IssueSummary.Should().Be("No issues found.");
    }

    [Fact]
    public void With_profile_checking_off_the_chip_and_the_summary_say_that_the_profile_was_not_checked()
    {
        var harness = new Harness();
        var off = new DocumentViewModel(Ordered("cia401"), new DeviceDocumentService(), harness.Localizer, harness.Clipboard, new SourceValidationOptions(false, true));

        off.Issues.Should().BeEmpty();
        off.ShowProfileChip.Should().BeTrue();
        off.IsProfileUnchecked.Should().BeTrue();
        off.ProfileTooltip.Should().Be("Device profile CiA 401 is not checked: the check is switched off in the options");
        off.IssueSummary.Should().Be("No issues found. Device profile CiA 401 was not checked.");

        off.ValidationOptions = SourceValidationOptions.All;

        off.IsProfileUnchecked.Should().BeFalse();
        off.ProfileTooltip.Should().Be("Checked against device profile CiA 401");
        off.IssueSummary.Should().Be("No issues found.");
    }

    // A template with the entries filled in that it leaves to its user, so that nothing is found.
    private static DeviceDocument Ordered(string id)
    {
        DeviceDocument device = Template(id);
        device.DeviceInfo.OrderCode = "T-1";
        device.DeviceInfo.VendorNumber = 1;
        device.ObjectDictionary.Objects[0x1018].SubObjects[1].DefaultValue = "0x00000001";
        return device;
    }

    [Fact]
    public void The_chip_tooltip_follows_a_language_change()
    {
        var harness = new Harness();
        var document = new DocumentViewModel(Template("cia401"), new DeviceDocumentService(), harness.Localizer, harness.Clipboard, SourceValidationOptions.All);
        harness.Main.Documents.Add(document);

        harness.Localizer.SetLanguage("de");

        document.ProfileTooltip.Should().Be("Gegen das Geräteprofil CiA 401 geprüft");
        document.ProfileText.Should().Be("CiA 401", "a protocol term is never translated");
    }

    [Fact]
    public void A_finding_says_where_it_comes_from_and_follows_a_language_change()
    {
        var harness = new Harness();
        var service = new Recording([Raw("PRF002"), Raw("INVALID_NODE_ID"), Raw("OBJ005")]);
        var document = new DocumentViewModel(Template("cia401"), service, harness.Localizer, harness.Clipboard, SourceValidationOptions.All);
        harness.Main.Documents.Add(document);

        string OriginOf(string code) => document.Issues.Single(i => i.Code == code).OriginText;

        OriginOf("PRF002").Should().Be("Device profile CiA 401");
        OriginOf("INVALID_NODE_ID").Should().Be("Reader");
        OriginOf("OBJ005").Should().Be("File text");

        harness.Localizer.SetLanguage("de");

        OriginOf("PRF002").Should().Be("Geräteprofil CiA 401");
        OriginOf("INVALID_NODE_ID").Should().Be("Leser");
        OriginOf("OBJ005").Should().Be("Dateitext");
    }

    [Fact]
    public async Task A_finding_of_the_model_has_the_model_as_its_source()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-sections.eds"));

        ValidationIssueViewModel finding = harness.Document.Issues.First(i => !i.IsFromSource);

        finding.Origin.Should().Be(FindingOrigin.Model);
        finding.OriginText.Should().Be("Model");
    }

    [Fact]
    public void A_profile_finding_without_a_line_reaches_the_panel()
    {
        var harness = new Harness();
        var service = new Recording([new IniValidationIssue(IniValidationSeverity.Warning, "PRF001", "x.eds", null, "1000", null, null, "Required profile object 6000h is missing.")]);

        var document = new DocumentViewModel(Template("cia401"), service, harness.Localizer, harness.Clipboard, SourceValidationOptions.All);

        ValidationIssueViewModel finding = document.Issues.Should().ContainSingle().Subject;
        finding.Origin.Should().Be(FindingOrigin.Profile);
        finding.HasLine.Should().BeFalse();
    }

    [Fact]
    public async Task The_palette_toggles_both_options()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        CommandPaletteViewModel palette = harness.Main.Palette;

        void Run(string title)
        {
            palette.Open();
            palette.Query = title;
            palette.Run(palette.Results.First(r => r.Title == title));
        }

        foreach ((string key, bool isOn) in new[] { ("Palette_DataSheetCheckOff", false), ("Palette_DataSheetCheckOn", true) })
        {
            Run(harness.Localizer[key]);
            harness.Settings.CheckDataSheet.Should().Be(isOn);
        }

        Run("Do not check the device profile");
        harness.Settings.CheckDeviceProfile.Should().BeFalse();
        harness.Document.ValidationOptions.CheckProfile.Should().BeFalse();

        Run("Check the device profile");
        harness.Settings.CheckDeviceProfile.Should().BeTrue();

        Run("Hide what the reader tolerated");
        harness.Settings.ShowReaderDiagnostics.Should().BeFalse();

        Run("Show what the reader tolerated");
        harness.Settings.ShowReaderDiagnostics.Should().BeTrue();
    }
}
