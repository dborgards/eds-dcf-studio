using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Validation;

public sealed class ProjectRulesTests : IDisposable
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 21, 9, 30, 15, TimeSpan.Zero);

    private readonly TempProject _project = new();
    private readonly DeviceDocumentService _service = new();

    public void Dispose() => _project.Dispose();

    private async Task<DocumentCheck> CheckAsync(string path, IProjectRulesLoader? loader = null)
    {
        DeviceDocument document = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        return DocumentChecker.Check(document, _service, SourceValidationOptions.All, new ProjectRulesResolver(loader));
    }

    private static DocumentFinding[] Mandatory(DocumentCheck check) => [.. check.Findings.Where(f => f.Code == "MND002")];

    [Fact]
    public async Task Without_a_configuration_the_file_is_checked_as_before_and_nothing_is_said_about_rules()
    {
        string file = _project.BrokenNode("a.dcf");

        DocumentCheck check = await CheckAsync(file);

        check.Rules.Status.Should().Be(ProjectRulesStatus.None);
        check.Rules.Found.Should().BeFalse();
        Mandatory(check).Should().HaveCount(2).And.OnlyContain(f => !f.IsError);
    }

    [Fact]
    public async Task A_configuration_beside_the_file_turns_a_rule_off()
    {
        string file = _project.BrokenNode("a.dcf");
        string config = _project.Config(string.Empty, """{ "severity": { "MND002": "none" } }""");

        DocumentCheck check = await CheckAsync(file);

        check.Rules.Status.Should().Be(ProjectRulesStatus.Applied);
        check.Rules.ConfigurationPath.Should().Be(config);
        check.Rules.ConfigurationFileName.Should().Be("edsdcf-check.json");
        check.Rules.Changes.Should().ContainSingle().Which.Should().Be(new RuleChange("MND002", null));
        Mandatory(check).Should().BeEmpty("the rule is off, so the finding the tool would not report is not shown either");
        check.Findings.Should().Contain(f => f.Code == null || f.Code.Length == 0, "findings of the model validation have no rule code and are not affected");
    }

    [Fact]
    public async Task A_configuration_in_a_parent_folder_applies_to_files_below_it()
    {
        string file = _project.BrokenNode("deep/er/a.dcf");
        string config = _project.Config(string.Empty, """{ "severity": { "MND002": "none" } }""");

        DocumentCheck check = await CheckAsync(file);

        check.Rules.ConfigurationPath.Should().Be(config);
        Mandatory(check).Should().BeEmpty();
    }

    [Fact]
    public async Task The_nearest_configuration_wins()
    {
        string file = _project.BrokenNode("sub/a.dcf");
        _project.Config(string.Empty, """{ "severity": { "MND002": "none" } }""");
        string near = _project.Config("sub", """{ "severity": { "MND002": "error" } }""");

        DocumentCheck check = await CheckAsync(file);

        check.Rules.ConfigurationPath.Should().Be(near);
        Mandatory(check).Should().HaveCount(2, "the parent's configuration is not looked at").And.OnlyContain(f => f.IsError);
    }

    [Fact]
    public async Task A_changed_severity_shows_on_the_finding_and_in_the_list_of_changes()
    {
        string file = _project.BrokenNode("a.dcf");
        _project.Config(string.Empty, """{ "severity": { "MND002": "error" } }""");

        DocumentCheck check = await CheckAsync(file);

        Mandatory(check).Should().HaveCount(2).And.OnlyContain(f => f.IsError);
        check.Rules.Changes.Should().ContainSingle().Which.Should().Be(new RuleChange("MND002", IniValidationSeverity.Error));
        check.Rules.Changes[0].SettingName.Should().Be("error");
    }

    [Fact]
    public async Task An_override_by_glob_applies_to_one_file_and_not_to_another()
    {
        string legacy = _project.BrokenNode("legacy/old.dcf");
        string current = _project.BrokenNode("new/new.dcf");
        _project.Config(string.Empty, """{ "overrides": [ { "files": [ "legacy/*.dcf" ], "severity": { "MND002": "none" } } ] }""");

        DocumentCheck forLegacy = await CheckAsync(legacy);
        DocumentCheck forCurrent = await CheckAsync(current);

        Mandatory(forLegacy).Should().BeEmpty();
        forLegacy.Rules.Changes.Should().ContainSingle();
        Mandatory(forCurrent).Should().HaveCount(2);
        forCurrent.Rules.Changes.Should().BeEmpty();
        forCurrent.Rules.Status.Should().Be(ProjectRulesStatus.Applied, "the configuration is in force, it just changes nothing here");
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{ "severity": { "ZZZ999": "none" } }""")]
    [InlineData("""{ "severity": { "MND002": "loud" } }""")]
    public async Task An_invalid_configuration_leads_to_an_unconfigured_check_and_says_why(string json)
    {
        string file = _project.BrokenNode("a.dcf");
        string config = _project.Config(string.Empty, json);

        DocumentCheck check = await CheckAsync(file);

        check.Rules.Status.Should().Be(ProjectRulesStatus.Invalid);
        check.Rules.ConfigurationPath.Should().Be(config);
        check.Rules.Error.Should().NotBeNullOrWhiteSpace();
        check.Rules.IsExcluded.Should().BeFalse();
        check.Rules.Changes.Should().BeEmpty();
        Mandatory(check).Should().HaveCount(2, "no rule of the broken file is applied");
    }

    [Theory]
    [InlineData(typeof(FileNotFoundException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(DirectoryNotFoundException))]
    public async Task A_configuration_that_cannot_be_read_does_not_break_the_validation(Type failure)
    {
        string file = _project.BrokenNode("a.dcf");
        string config = _project.PathOf(CanOpenValidationConfiguration.DefaultFileName);

        DocumentCheck check = await CheckAsync(file, new FixedLoader(config, failure: (Exception)Activator.CreateInstance(failure, "no access")!));

        check.Rules.Status.Should().Be(ProjectRulesStatus.Invalid);
        check.Rules.Error.Should().Be("no access");
        Mandatory(check).Should().HaveCount(2);
    }

    [Fact]
    public async Task A_configuration_that_excludes_the_file_does_not_stop_the_check_of_an_opened_document()
    {
        string file = _project.BrokenNode("vendor/a.dcf");
        _project.Config(string.Empty, """{ "exclude": [ "vendor/**" ] }""");

        DocumentCheck check = await CheckAsync(file);

        check.Rules.IsExcluded.Should().BeTrue();
        Mandatory(check).Should().HaveCount(2, "a document the user opens is always checked");
    }

    [Fact]
    public async Task The_configuration_is_read_again_at_every_check()
    {
        string file = _project.BrokenNode("a.dcf");
        _project.Config(string.Empty, """{ "severity": { "MND002": "none" } }""");
        var loader = new CountingLoader();
        DeviceDocument document = await _service.OpenAsync(file, TestContext.Current.CancellationToken);
        var resolver = new ProjectRulesResolver(loader);

        Mandatory(DocumentChecker.Check(document, _service, null, resolver)).Should().BeEmpty();
        _project.Config(string.Empty, """{ "severity": { "MND002": "error" } }""");
        DocumentCheck second = DocumentChecker.Check(document, _service, null, resolver);

        Mandatory(second).Should().HaveCount(2).And.OnlyContain(f => f.IsError);
        loader.Loads.Should().Be(2);
    }

    [Fact]
    public void A_document_without_a_file_has_no_configuration_and_the_loader_is_not_asked()
    {
        var loader = new CountingLoader();
        var resolver = new ProjectRulesResolver(loader);

        DeviceDocument created = _service.CreateFromTemplate(
            DeviceTemplates.All[0],
            new NewDeviceOptions("Vendor", "Product"));
        DocumentCheck check = DocumentChecker.Check(created, _service, SourceValidationOptions.All, resolver);

        check.Rules.Should().BeSameAs(ProjectRules.None);
        resolver.Resolve(null).Should().BeSameAs(ProjectRules.None);
        loader.Finds.Should().Be(0);
        loader.Loads.Should().Be(0);
    }

    [Fact]
    public async Task The_options_the_check_ran_with_carry_the_configuration_so_that_the_text_is_validated_the_same_way_again()
    {
        string file = _project.BrokenNode("a.dcf");
        _project.Config(string.Empty, """{ "severity": { "MND002": "none" } }""");
        DocumentCheck check = await CheckAsync(file);
        DeviceDocument document = await _service.OpenAsync(file, TestContext.Current.CancellationToken);

        _service.ValidateSource(document, _service.GetSourceText(document)!, check.Options).Should().NotContain(i => i.Code == "MND002");
        _service.ValidateSource(document, _service.GetSourceText(document)!, SourceValidationOptions.All).Should().Contain(i => i.Code == "MND002");
    }

    [Fact]
    public async Task A_folder_run_does_not_check_excluded_files_and_counts_them()
    {
        _project.BrokenNode("a.dcf");
        _project.BrokenNode("vendor/b.dcf");
        _project.Write("vendor/not-even-valid.eds", "this is not a device description");
        string config = _project.Config(string.Empty, """{ "exclude": [ "vendor/**" ] }""");
        var validator = new FolderValidator(_service);

        FolderListing listing = await validator.ListAsync(_project.Root, TestContext.Current.CancellationToken);
        List<FolderFileResult> results = await RunAsync(validator, listing);

        results.Select(r => r.File.RelativePath).Should().Equal("a.dcf", "vendor/b.dcf", "vendor/not-even-valid.eds");
        results[0].Status.Should().Be(FolderFileStatus.Errors, "the model validation reports the missing names as errors");
        results[1].Status.Should().Be(FolderFileStatus.Excluded);
        results[2].Status.Should().Be(FolderFileStatus.Excluded, "an excluded file is not read, so it is not unreadable either");
        results[1].Report.Should().BeNull();
        results[1].Failure.Should().BeNull();
        results[1].ErrorCount.Should().Be(0);
        results[1].Rules!.ConfigurationPath.Should().Be(config);

        FolderTotals totals = FolderTotals.Of(results);
        totals.Files.Should().Be(3);
        totals.ExcludedFiles.Should().Be(2);
        totals.UnreadableFiles.Should().Be(0);
        totals.FilesWithErrors.Should().Be(1);
    }

    [Fact]
    public async Task Each_file_of_a_run_gets_its_nearest_configuration_and_each_is_read_once()
    {
        for (int i = 0; i < 4; i++)
        {
            _project.BrokenNode($"top/f{i}.dcf");
            _project.BrokenNode($"sub/f{i}.dcf");
            _project.BrokenNode($"plain/f{i}.dcf");
        }

        string rootConfig = _project.Config("top", """{ "severity": { "MND002": "none" } }""");
        string subConfig = _project.Config("sub", """{ "severity": { "MND002": "error" } }""");
        var loader = new CountingLoader();
        var validator = new FolderValidator(_service, loader);

        List<FolderFileResult> results = await RunAsync(validator, await validator.ListAsync(_project.Root, TestContext.Current.CancellationToken));

        loader.Loads.Should().Be(2, "twelve files, two configuration files, each read once");
        loader.Finds.Should().BeLessThanOrEqualTo(3, "the lookup is made once for each folder");
        results.Where(r => r.File.RelativePath.StartsWith("top/", StringComparison.Ordinal)).Should().OnlyContain(r => r.Report!.Findings.All(f => f.Code != "MND002") && r.Rules!.ConfigurationPath == rootConfig);
        results.Where(r => r.File.RelativePath.StartsWith("sub/", StringComparison.Ordinal)).Should().OnlyContain(r => r.Report!.Findings.Count(f => f.Code == "MND002" && f.Severity == ReportSeverity.Error) == 2 && r.Rules!.ConfigurationPath == subConfig);
        results.Where(r => r.File.RelativePath.StartsWith("plain/", StringComparison.Ordinal)).Should().OnlyContain(r => r.Report!.Findings.Count(f => f.Code == "MND002" && f.Severity == ReportSeverity.Warning) == 2 && !r.ProjectRules.Found);

        await RunAsync(validator, await validator.ListAsync(_project.Root, TestContext.Current.CancellationToken));
        loader.Loads.Should().Be(4, "the next run reads the configuration again, so that an edit takes effect");
    }

    [Fact]
    public async Task An_invalid_configuration_in_a_folder_run_checks_the_files_without_it_and_is_named()
    {
        _project.BrokenNode("a.dcf");
        _project.BrokenNode("b.dcf");
        string config = _project.Config(string.Empty, """{ "severity": { "ZZZ999": "none" } }""");
        var loader = new CountingLoader();
        var validator = new FolderValidator(_service, loader);

        List<FolderFileResult> results = await RunAsync(validator, await validator.ListAsync(_project.Root, TestContext.Current.CancellationToken));

        loader.Loads.Should().Be(1, "an invalid file is not read again for every file either");
        results.Should().OnlyContain(r => r.Report!.Findings.Count(f => f.Code == "MND002") == 2 && r.Rules!.Status == ProjectRulesStatus.Invalid);
        ProjectConfigurationUse use = ProjectConfigurationUse.Of(results).Should().ContainSingle().Subject;
        use.Path.Should().Be(config);
        use.Status.Should().Be(ProjectRulesStatus.Invalid);
        use.Files.Should().Be(2);
        use.Error.Should().NotBeNullOrWhiteSpace();
    }

    private static async Task<List<FolderFileResult>> RunAsync(FolderValidator validator, FolderListing listing)
    {
        List<FolderFileResult> results = [];
        await foreach (FolderFileResult result in validator.ValidateAsync(listing, SourceValidationOptions.All, "0.4.0", Stamp, TestContext.Current.CancellationToken))
        {
            results.Add(result);
        }

        return results;
    }
}
