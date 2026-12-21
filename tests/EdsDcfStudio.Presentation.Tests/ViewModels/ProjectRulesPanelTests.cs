using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ProjectRulesPanelTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new();

    public ProjectRulesPanelTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // The sample node without vendor and product name: two MND002 warnings of the text validator.
    private string BrokenNode(string relativePath)
    {
        string path = Path.Join(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(
            path,
            File.ReadLines(Harness.TestFile("sample-node.dcf"))
                .Where(l => !l.StartsWith("VendorName=", StringComparison.Ordinal) && !l.StartsWith("ProductName=", StringComparison.Ordinal)));
        return path;
    }

    private string Config(string json, string directory = "")
    {
        string path = Path.Join(_root, directory, CanOpenValidationConfiguration.DefaultFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
        return path;
    }

    private async Task<(Harness Harness, DocumentViewModel Document)> OpenAsync(string path)
    {
        var harness = new Harness();
        DeviceDocument device = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        var document = new DocumentViewModel(device, _service, harness.Localizer, harness.Clipboard, SourceValidationOptions.All);
        harness.Main.Documents.Add(document);
        return (harness, document);
    }

    private static int Mandatory(DocumentViewModel document) => document.Issues.Count(i => i.Code == "MND002");

    [Fact]
    public async Task Without_a_configuration_nothing_extra_is_shown()
    {
        (_, DocumentViewModel document) = await OpenAsync(BrokenNode("a.dcf"));

        document.ProjectRulesState.IsVisible.Should().BeFalse();
        document.ProjectRulesState.HasNotice.Should().BeFalse();
        document.ProjectRulesState.Changes.Should().BeEmpty();
        Mandatory(document).Should().Be(2);
    }

    [Fact]
    public void A_new_document_has_no_configuration()
    {
        var harness = new Harness();
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.All[0], new NewDeviceOptions("Vendor", "Product"));

        var document = new DocumentViewModel(created, _service, harness.Localizer, harness.Clipboard, SourceValidationOptions.All);

        document.ProjectRulesState.IsVisible.Should().BeFalse();
    }

    [Fact]
    public async Task An_applied_configuration_shows_its_name_its_path_and_what_it_changes()
    {
        string file = BrokenNode("a.dcf");
        string config = Config("""{ "severity": { "MND002": "none", "OBJ010": "error" } }""");

        (_, DocumentViewModel document) = await OpenAsync(file);

        ProjectRulesViewModel rules = document.ProjectRulesState;
        rules.IsVisible.Should().BeTrue();
        rules.IsWarning.Should().BeFalse();
        rules.FileName.Should().Be("edsdcf-check.json");
        rules.Path.Should().Be(config);
        rules.ChipTooltip.Should().Be($"Project configuration: {config}");
        rules.Summary.Should().Be("Rules changed for this file: 2");
        rules.HasNotice.Should().BeFalse();
        rules.Changes.Select(c => (c.Code, c.SettingText)).Should().Equal(("MND002", "off"), ("OBJ010", "error"));
        rules.Changes[0].IsOff.Should().BeTrue();
        rules.Changes[1].RuleTitle.Should().NotBeNullOrEmpty("the titles of the library's catalogue are shown as they are");
        Mandatory(document).Should().Be(0);
    }

    [Fact]
    public async Task A_configuration_that_changes_nothing_here_says_so()
    {
        string file = BrokenNode("a.dcf");
        Config("""{ "overrides": [ { "files": [ "other/*.dcf" ], "severity": { "MND002": "none" } } ] }""");

        (_, DocumentViewModel document) = await OpenAsync(file);

        document.ProjectRulesState.IsVisible.Should().BeTrue();
        document.ProjectRulesState.Summary.Should().Be("This configuration changes no rules for this file.");
        document.ProjectRulesState.HasChanges.Should().BeFalse();
        Mandatory(document).Should().Be(2);
    }

    [Fact]
    public async Task An_invalid_configuration_is_announced_with_its_path_and_the_librarys_message_and_the_file_is_checked_without_it()
    {
        string file = BrokenNode("a.dcf");
        string config = Config("""{ "severity": { "ZZZ999": "none" } }""");
        DocumentCheck expected = DocumentChecker.Check(await _service.OpenAsync(file, TestContext.Current.CancellationToken), _service, SourceValidationOptions.All, new ProjectRulesResolver());

        (_, DocumentViewModel document) = await OpenAsync(file);

        ProjectRulesViewModel rules = document.ProjectRulesState;
        string reason = expected.Rules.Error!;
        reason.Should().NotBeNullOrWhiteSpace();
        rules.IsVisible.Should().BeTrue();
        rules.IsWarning.Should().BeTrue();
        rules.HasNotice.Should().BeTrue();
        rules.Notice.Should().Contain(config).And.Contain(reason).And.StartWith("The project configuration");
        rules.Summary.Should().Contain("could not be used");
        rules.Changes.Should().BeEmpty();
        Mandatory(document).Should().Be(2, "it must be impossible to believe the rules were applied");
    }

    [Fact]
    public async Task An_excluded_file_that_is_opened_is_checked_and_the_panel_says_that_the_configuration_excludes_it()
    {
        string file = BrokenNode("vendor/a.dcf");
        string config = Config("""{ "exclude": [ "vendor/**" ] }""");

        (_, DocumentViewModel document) = await OpenAsync(file);

        document.ProjectRulesState.IsWarning.Should().BeTrue();
        document.ProjectRulesState.Notice.Should().Contain(config).And.Contain("excludes this file").And.Contain("edsdcf-check");
        Mandatory(document).Should().Be(2);
    }

    [Fact]
    public async Task An_edited_configuration_takes_effect_at_the_next_validation_and_a_removed_one_disappears()
    {
        string file = BrokenNode("a.dcf");
        string config = Config("""{ "severity": { "MND002": "none" } }""");
        (_, DocumentViewModel document) = await OpenAsync(file);
        Mandatory(document).Should().Be(0);

        File.WriteAllText(config, """{ "severity": { "MND002": "error" } }""");
        document.Validate();

        Mandatory(document).Should().Be(2);
        document.Issues.Where(i => i.Code == "MND002").Should().OnlyContain(i => i.IsError);
        document.ProjectRulesState.Changes.Should().ContainSingle().Which.SettingText.Should().Be("error");

        File.WriteAllText(config, "{ broken");
        document.Validate();

        document.ProjectRulesState.HasNotice.Should().BeTrue();
        document.Issues.Where(i => i.Code == "MND002").Should().OnlyContain(i => i.IsWarning);

        File.Delete(config);
        document.Validate();

        document.ProjectRulesState.IsVisible.Should().BeFalse();
        document.ProjectRulesState.HasNotice.Should().BeFalse();
        document.ProjectRulesState.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task The_source_pane_marks_findings_with_the_same_configuration()
    {
        string file = BrokenNode("a.dcf");
        Config("""{ "severity": { "MND002": "none" } }""");
        (_, DocumentViewModel document) = await OpenAsync(file);

        document.ShowSource = true;

        document.Source!.ValidationOptions!.Rules.Should().NotBeNull();
        document.Source.ValidationOptions.Rules!.Status.Should().Be(ProjectRulesStatus.Applied);
    }

    [Fact]
    public async Task The_report_of_the_document_names_the_configuration()
    {
        string file = BrokenNode("a.dcf");
        string config = Config("""{ "severity": { "MND002": "none" } }""");
        (_, DocumentViewModel document) = await OpenAsync(file);

        EdsDcfStudio.Core.Reports.ValidationReport report = document.CreateReport("0.4.0", Now);

        report.ProjectRules.Status.Should().Be(ProjectRulesStatus.Applied);
        report.ProjectRules.ConfigurationPath.Should().Be(config);
    }

    [Fact]
    public async Task A_language_change_renders_the_texts_again_but_not_the_path_the_codes_or_the_librarys_message()
    {
        string file = BrokenNode("a.dcf");
        string config = Config("""{ "severity": { "MND002": "none" } }""");
        (Harness harness, DocumentViewModel document) = await OpenAsync(file);
        ProjectRulesViewModel rules = document.ProjectRulesState;

        harness.Localizer.SetLanguage("de");

        rules.ChipTooltip.Should().Be($"Projektkonfiguration: {config}");
        rules.Summary.Should().Be("Für diese Datei geänderte Regeln: 1");
        rules.Changes[0].SettingText.Should().Be("aus");
        rules.Changes[0].Code.Should().Be("MND002");
        rules.FileName.Should().Be("edsdcf-check.json");

        File.WriteAllText(config, "{ broken");
        document.Validate();
        string reason = rules.Notice;

        reason.Should().StartWith("Die Projektkonfiguration").And.Contain(config);
        harness.Localizer.SetLanguage("en");
        rules.Notice.Should().StartWith("The project configuration").And.Contain(config);
    }

    private static async Task<Harness> ValidatedFolderAsync(string folder, string? language = null)
    {
        var harness = new Harness(folder: folder, time: new FixedClock(Now));
        if (language is not null)
        {
            harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == language);
        }

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);
        return harness;
    }

    [Fact]
    public async Task The_folder_summary_counts_excluded_files_and_shows_them_as_a_state_of_their_own()
    {
        BrokenNode("a.dcf");
        BrokenNode("vendor/b.dcf");
        string config = Config("""{ "exclude": [ "vendor/**" ] }""");

        Harness harness = await ValidatedFolderAsync(_root);

        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        summary.Totals.ExcludedFiles.Should().Be(1);
        summary.Totals.UnreadableFiles.Should().Be(0);
        FolderRowViewModel excluded = summary.Rows.Single(r => r.RelativePath == "vendor/b.dcf");
        excluded.Status.Should().Be(FolderFileStatus.Excluded);
        excluded.StateText.Should().Be("Excluded");
        excluded.IsExcludedState.Should().BeTrue();
        excluded.IsErrorState.Should().BeFalse();
        excluded.HasFindings.Should().BeFalse();
        excluded.Reason.Should().Contain(config);
        summary.HasConfiguration.Should().BeTrue();
        summary.ConfigurationText.Should().Contain(config).And.Contain("files covered: 2");

        summary.OnlyWithFindings = true;
        summary.Rows.Should().NotContain(r => r.IsExcludedState);
    }

    [Fact]
    public async Task The_folder_summary_says_when_a_configuration_was_found_invalid_and_follows_the_language()
    {
        BrokenNode("a.dcf");
        string config = Config("{ broken");

        Harness harness = await ValidatedFolderAsync(_root);

        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        summary.ConfigurationText.Should().Contain(config).And.Contain("could not be used");
        summary.Rows.Should().ContainSingle().Which.Result.Rules!.Status.Should().Be(ProjectRulesStatus.Invalid);

        harness.Localizer.SetLanguage("de");

        summary.ConfigurationText.Should().Contain(config).And.Contain("konnte nicht verwendet werden");
    }

    [Fact]
    public async Task A_second_folder_run_reads_the_configuration_again()
    {
        BrokenNode("a.dcf");
        string config = Config("""{ "severity": { "MND002": "none" } }""");
        Harness harness = await ValidatedFolderAsync(_root);
        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        summary.Rows.Single().Result.Report!.Findings.Should().NotContain(f => f.Code == "MND002");

        File.WriteAllText(config, """{ "severity": { "MND002": "error" } }""");
        await summary.ValidateAgainCommand.ExecuteAsync(null);

        summary.Rows.Single().Result.Report!.Findings.Count(f => f.Code == "MND002").Should().Be(2);
    }
}
