using EdsDcfNet.Compatibility;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class CompareTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    // The sample device with another heartbeat time, another product name and without its last object.
    private string MakeRevision(string name = "revision.eds")
    {
        string path = Path.Join(_files.Directory, name);
        string text = File.ReadAllText(Harness.TestFile("sample-device.eds"));
        text = text.Replace("ProductName=", "ProductName=New ", StringComparison.Ordinal);
        int section = text.IndexOf("[1017]", StringComparison.Ordinal);
        int value = text.IndexOf("DefaultValue=", section, StringComparison.Ordinal);
        int end = text.IndexOfAny(['\r', '\n'], value);
        File.WriteAllText(path, text[..value] + "DefaultValue=777" + text[end..]);
        return path;
    }

    private static async Task<CompareViewModel> EnterAsync(Harness harness)
    {
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        await harness.Main.Compare.Running;
        return harness.Main.Compare;
    }

    [Fact]
    public async Task Without_documents_the_view_asks_for_two_files()
    {
        var harness = new Harness();

        CompareViewModel compare = await EnterAsync(harness);

        harness.Main.IsShowingCompare.Should().BeTrue();
        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "Export comparison report";
        harness.Main.Palette.Results.Single().Detail.Should().Be("Compare two files first");
        harness.Main.Palette.Close();
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        harness.Main.ShowWelcome.Should().BeFalse();
        harness.Main.ShowFolderEmpty.Should().BeFalse();
        compare.ShowPrompt.Should().BeTrue();
        compare.HasResult.Should().BeFalse();
        harness.Main.CloseDocumentCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Two_open_documents_are_compared_at_once_with_the_one_in_front_on_the_right()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());

        CompareViewModel compare = await EnterAsync(harness);

        compare.Left!.Title.Should().Be("sample-device.eds");
        compare.Right!.Title.Should().Be("revision.eds");
        compare.Rows.Select(r => (r.Address, r.Name)).Should().Contain([("", "[DeviceInfo]")]);
        ComparisonRowViewModel heartbeat = compare.Rows.Single(r => r.Address == "0x1017");
        heartbeat.KindText.Should().Be("Changed");
        heartbeat.Attributes.Should().ContainSingle(a => a.Name == "DefaultValue" && a.Right == "777");
        compare.SummaryText.Should().Be("Only left: 0 · Only right: 0 · Changed: 2");
        compare.HasNote.Should().BeFalse();
    }

    [Fact]
    public async Task With_three_documents_the_left_side_is_the_users_choice()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        await harness.Main.OpenFileAsync(MakeRevision());

        CompareViewModel compare = await EnterAsync(harness);

        compare.Left.Should().BeNull();
        compare.Right!.Title.Should().Be("revision.eds");
        compare.ShowPrompt.Should().BeTrue();
        compare.Sources.Should().HaveCount(3);

        compare.Left = compare.Sources[0];
        await compare.Running;

        compare.HasResult.Should().BeTrue();
    }

    [Fact]
    public async Task Files_are_compared_without_opening_them()
    {
        var harness = new Harness();
        CompareViewModel compare = await EnterAsync(harness);

        harness.FilePicker.OpenPath = Harness.TestFile("sample-device.eds");
        await compare.ChooseLeftFileCommand.ExecuteAsync(null);
        harness.FilePicker.OpenPath = MakeRevision();
        await compare.ChooseRightFileCommand.ExecuteAsync(null);

        compare.HasResult.Should().BeTrue();
        compare.Rows.Should().HaveCount(2);
        harness.Main.Documents.Should().BeEmpty();

        harness.FilePicker.OpenPath = null;
        await compare.ChooseRightFileCommand.ExecuteAsync(null);
        compare.Right!.Title.Should().Be("revision.eds", "a cancelled dialog changes nothing");
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_named_and_the_other_side_stays()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        CompareViewModel compare = await EnterAsync(harness);
        string broken = Path.Join(_files.Directory, "broken.xdd");
        File.WriteAllText(broken, "<nonsense");

        harness.FilePicker.OpenPath = broken;
        await compare.ChooseLeftFileCommand.ExecuteAsync(null);

        compare.HasResult.Should().BeFalse();
        compare.ErrorText.Should().Contain("broken.xdd");
        compare.ShowPrompt.Should().BeFalse();
        compare.Right!.Title.Should().Be("sample-device.eds");
    }

    [Fact]
    public async Task The_switches_filter_by_kind()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        CompareViewModel compare = await EnterAsync(harness);

        compare.ShowDescriptions = false;
        compare.Rows.Select(r => r.Address).Should().Equal("0x1017");
        compare.SummaryText.Should().Be("Only left: 0 · Only right: 0 · Changed: 1");

        compare.ShowValues = false;
        compare.Rows.Should().BeEmpty();
        compare.ShowNoMatches.Should().BeTrue();
        compare.ShowSame.Should().BeFalse();
    }

    [Fact]
    public async Task Swapping_exchanges_the_sides_and_their_values()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        CompareViewModel compare = await EnterAsync(harness);

        await compare.SwapCommand.ExecuteAsync(null);

        compare.Left!.Title.Should().Be("revision.eds");
        compare.Rows.Single(r => r.Address == "0x1017").Attributes.Single().Left.Should().Be("777");
    }

    [Fact]
    public async Task Coming_back_compares_what_was_edited_and_leaves_an_unchanged_result_alone()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        CompareViewModel compare = await EnterAsync(harness);
        ComparisonRowViewModel[] before = [.. compare.Rows];
        compare.SelectedRow = before[^1];

        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        await EnterAsync(harness);

        compare.Rows.Should().Equal(before);
        compare.SelectedRow.Should().BeSameAs(before[^1]);

        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "888";
        field.Commit();
        await EnterAsync(harness);

        compare.Rows.Single(r => r.Address == "0x1017").Attributes.Single().Right.Should().Be("888");
        compare.SelectedRow!.Address.Should().Be("0x1017", "the choice follows its object");
    }

    [Fact]
    public async Task A_row_shows_its_object_in_the_document_and_opens_a_file_for_it()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        CompareViewModel compare = await EnterAsync(harness);
        harness.FilePicker.OpenPath = MakeRevision();
        await compare.ChooseLeftFileCommand.ExecuteAsync(null);
        await compare.SwapCommand.ExecuteAsync(null);

        await compare.ShowRowCommand.ExecuteAsync(compare.Rows.Single(r => r.Address == "0x1017"));

        harness.Main.ShowDocument.Should().BeTrue();
        harness.Document.Title.Should().Be("revision.eds");
        harness.Document.SelectedEntry!.Index.Should().Be(0x1017);
        compare.Right!.Document.Should().BeSameAs(harness.Document, "the open document takes the place of its file");
        compare.Sources.Should().HaveCount(2);
    }

    [Fact]
    public async Task An_object_only_the_left_side_has_is_shown_there()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        harness.Document.GoTo(0x1017, null);
        harness.Main.RemoveEntryCommand.Execute(null);
        CompareViewModel compare = await EnterAsync(harness);
        ComparisonRowViewModel row = compare.Rows.Single(r => r.Address == "0x1017");
        row.KindText.Should().Be("Only left");

        await compare.ShowRowCommand.ExecuteAsync(row);

        harness.Document.Title.Should().Be("sample-device.eds");
        harness.Document.SelectedEntry!.Index.Should().Be(0x1017);
    }

    [Fact]
    public async Task Closing_a_compared_document_leaves_its_file_and_an_unsaved_one_leaves_nothing()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Main.ConvertFormatCommand.Execute(null);
        CompareViewModel compare = await EnterAsync(harness);
        compare.HasSides.Should().BeTrue();
        compare.NoteText.Should().NotBeEmpty("an EDS and an XDD are two syntaxes");

        await harness.Main.CloseDocumentCommand.ExecuteAsync(compare.Left!.Document);
        compare.Left!.Document.Should().BeNull();
        compare.Left.Title.Should().Be("sample-device.eds");

        await harness.Main.CloseDocumentCommand.ExecuteAsync(compare.Right!.Document);
        compare.Right.Should().BeNull();
        compare.Sources.Should().ContainSingle();
    }

    [Fact]
    public async Task The_close_command_clears_the_sides_and_closes_no_document()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        CompareViewModel compare = await EnterAsync(harness);

        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Main.Documents.Should().HaveCount(2);
        harness.Main.IsShowingCompare.Should().BeTrue();
        compare.HasAnySide.Should().BeFalse();
        compare.Rows.Should().BeEmpty();
        compare.ShowPrompt.Should().BeTrue();
        harness.Main.CloseDocumentCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task An_older_comparison_that_ends_late_does_not_replace_a_newer_one()
    {
        var gate = new TaskCompletionSource();
        string slow = MakeRevision("slow.eds");
        var harness = new Harness(documents: new HookedDocuments((_, path, _) => path == slow ? gate.Task : Task.CompletedTask));
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        CompareViewModel compare = await EnterAsync(harness);
        harness.FilePicker.OpenPath = slow;
        Task late = compare.ChooseLeftFileCommand.ExecuteAsync(null);

        compare.Left = compare.Right;
        await compare.Running;
        compare.ShowSame.Should().BeTrue();
        gate.SetResult();
        await late;

        compare.ShowSame.Should().BeTrue();
        compare.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task The_texts_follow_the_language()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        CompareViewModel compare = await EnterAsync(harness);

        harness.Localizer.SetLanguage("de");

        compare.SummaryText.Should().Be("Nur links: 0 · Nur rechts: 0 · Geändert: 2");
        compare.Rows.Should().OnlyContain(r => r.KindText == "Geändert");
        harness.Main.CompareRailTooltip.Should().StartWith("Vergleich");
    }

    [Fact]
    public void A_value_one_side_does_not_state_is_a_dash_and_a_list_has_a_name()
    {
        var harness = new Harness();
        var row = new ComparisonRowViewModel(
            new ComparisonEntry(DifferenceKind.Changed, 0x1018, 1, "Vendor", DifferenceCategory.Structure,
            [
                new AttributeDifference("LowLimit", "", "5", DifferenceCategory.Value),
                new AttributeDifference(AttributeDifference.ObjectList, "MandatoryObjects", "OptionalObjects", DifferenceCategory.Structure),
            ]),
            harness.Localizer);

        row.Address.Should().Be("0x1018:01");
        row.Attributes.Should().Equal(new ComparedAttribute("LowLimit", "–", "5"), new ComparedAttribute("Object list", "MandatoryObjects", "OptionalObjects"));
    }

    [Theory]
    [InlineData("difference.html", "<!DOCTYPE html>")]
    [InlineData("difference.md", "# Comparison: sample-device.eds and revision.eds")]
    public async Task The_report_holds_what_the_filter_shows(string fileName, string expected)
    {
        string target = Path.Join(_files.Directory, fileName);
        var harness = new Harness(reportTo: target);
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        harness.Main.ExportCompareReportCommand.CanExecute(null).Should().BeFalse("the comparison is not in front");
        CompareViewModel compare = await EnterAsync(harness);
        compare.ShowDescriptions = false;
        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "Export comparison report";
        harness.Main.Palette.Results.Single().Detail.Should().Be("Only while its view is in front");
        harness.Main.Palette.Close();
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);

        harness.Main.ExportCompareReportCommand.CanExecute(null).Should().BeTrue();
        await harness.Main.ExportCompareReportCommand.ExecuteAsync(null);

        string text = File.ReadAllText(target);
        text.Should().Contain(expected).And.Contain("777").And.Contain("descriptive text").And.NotContain("ProductName");
        harness.FilePicker.SuggestedReportName.Should().Be("sample-device-revision-comparison");
        harness.FilePicker.OfferedReportFormats.Should().Equal(ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Pdf);
        harness.Main.StatusText.Should().Be($"Report written to {fileName}");
    }

    [Theory]
    [InlineData("difference.json")]
    [InlineData("difference.txt")]
    public async Task Another_extension_writes_no_report(string fileName)
    {
        string target = Path.Join(_files.Directory, fileName);
        var harness = new Harness(reportTo: target);
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        await EnterAsync(harness);

        await harness.Main.ExportCompareReportCommand.ExecuteAsync(null);

        File.Exists(target).Should().BeFalse();
        harness.Main.StatusText.Should().Be($"Report not written: {fileName} must end in .html, .md or .pdf");
    }

    [Fact]
    public async Task Without_two_sides_there_is_no_report()
    {
        var harness = new Harness();

        await EnterAsync(harness);

        harness.Main.ExportCompareReportCommand.CanExecute(null).Should().BeFalse();
    }

    // As MakeRevision, and the heartbeat time can no longer be written.
    private string MakeIncompatibleRevision()
    {
        string path = MakeRevision("incompatible.eds");
        string text = File.ReadAllText(path);
        int access = text.IndexOf("AccessType=rw", text.IndexOf("[1017]", StringComparison.Ordinal), StringComparison.Ordinal);
        File.WriteAllText(path, text[..access] + "AccessType=ro" + text[(access + "AccessType=rw".Length)..]);
        return path;
    }

    private static async Task<CompareViewModel> EnterRatedAsync(Harness harness)
    {
        CompareViewModel compare = await EnterAsync(harness);
        compare.RateCompatibility = true;
        await compare.Running;
        return compare;
    }

    [Fact]
    public async Task The_rating_is_off_until_it_is_asked_for_and_goes_away_again()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        CompareViewModel compare = await EnterAsync(harness);
        compare.HasCompatibility.Should().BeFalse();
        compare.Rows.Should().OnlyContain(r => !r.HasImpact && r.ImpactText.Length == 0 && !r.HasReason && r.Attributes.All(a => !a.HasReason));
        string spoken = compare.Rows[0].ToString();

        compare.RateCompatibility = true;
        await compare.Running;
        compare.HasCompatibility.Should().BeTrue();
        compare.Rows.Should().OnlyContain(r => r.HasImpact && r.Attributes.All(a => a.HasReason));

        compare.RateCompatibility = false;
        await compare.Running;
        compare.HasCompatibility.Should().BeFalse();
        compare.Rows[0].ToString().Should().Be(spoken);
    }

    [Fact]
    public async Task The_most_severe_difference_comes_first_with_its_reason_and_the_verdict_ignores_the_filter()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeIncompatibleRevision());

        CompareViewModel compare = await EnterRatedAsync(harness);

        compare.IsIncompatible.Should().BeTrue();
        ComparisonRowViewModel first = compare.Rows[0];
        (first.Address, first.IsBreaking, first.IsToReview, first.IsExtension).Should().Be(("0x1017", true, false, false));
        first.ImpactText.Should().Be(harness.Localizer["Compat_Impact_Breaking"]);
        first.Attributes.Single(a => a.Name == "AccessType").Reason.Should().Contain(harness.Localizer["Compat_CMP006"]).And.Contain(harness.Localizer["Compat_Audience_ExistingConfigurations"]);
        first.ToString().Should().Contain(first.ImpactText).And.Contain(harness.Localizer["Compat_CMP006"]);
        string verdict = compare.CompatibilityText;
        verdict.Should().StartWith(harness.Localizer["Compat_NotCompatible"]);

        compare.ShowValues = false;
        compare.ShowStructure = false;

        compare.CompatibilityText.Should().Be(verdict);
        compare.Rows.Should().ContainSingle().Which.Impact.Should().Be(CompatibilityImpact.Editorial);
    }

    [Fact]
    public async Task The_verdict_follows_the_sides_and_the_language()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        CompareViewModel compare = await EnterRatedAsync(harness);
        compare.IsIncompatible.Should().BeFalse();
        compare.CompatibilityText.Should().StartWith(harness.Localizer["Compat_ReviewNeeded"]);

        harness.Localizer.SetLanguage("de");
        compare.CompatibilityText.Should().StartWith(harness.Localizer["Compat_ReviewNeeded"]);
        compare.Rows[0].ImpactText.Should().Be(harness.Localizer["Compat_Impact_Review"]);
        compare.Rows[0].Attributes[0].Reason.Should().Contain(harness.Localizer["Compat_CMP016"]);

        compare.Left = compare.Right;
        await compare.Running;
        compare.Rows.Should().BeEmpty();
        compare.CompatibilityText.Should().StartWith(harness.Localizer["Compat_Compatible"]);
    }

    [Fact]
    public async Task An_object_on_one_side_says_why_in_the_row()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        harness.Main.ActiveDocument!.GoTo(0x2000, null);
        harness.Main.ActiveDocument.Run(StructureAction.Remove);

        CompareViewModel compare = await EnterRatedAsync(harness);

        ComparisonRowViewModel removed = compare.Rows[0];
        (removed.Address, removed.IsBreaking, removed.HasReason).Should().Be(("0x2000", true, true));
        removed.ReasonText.Should().Contain(harness.Localizer["Compat_CMP001"]);
    }

    [Fact]
    public async Task The_report_has_the_rating_when_the_view_has_it()
    {
        string target = Path.Join(_files.Directory, "rated.md");
        var harness = new Harness(reportTo: target);
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(MakeRevision());
        await EnterRatedAsync(harness);

        await harness.Main.ExportCompareReportCommand.ExecuteAsync(null);

        File.ReadAllText(target).Should().Contain("**Compatibility:** Review needed").And.Contain("| Rating | Why |");
    }

    private static async Task<(Harness Harness, CompareViewModel Compare)> RateValveAsync(string? reportTo = null, params string[] machines)
    {
        var harness = new Harness(reportTo: reportTo);
        await harness.Main.OpenFileAsync(Harness.TestFile("valve-1.0.eds"));
        await harness.Main.OpenFileAsync(Harness.TestFile("valve-2.0.eds"));
        CompareViewModel compare = await EnterRatedAsync(harness);
        harness.FilePicker.ConfigurationPaths = machines;
        await compare.ChooseConfigurationsCommand.ExecuteAsync(null);
        return (harness, compare);
    }

    // The machine with other lines.
    private string MakeMachine(string name, Func<string, string> change)
    {
        string path = Path.Join(_files.Directory, name);
        File.WriteAllText(path, change(File.ReadAllText(Harness.TestFile("machine-4711.dcf"))));
        return path;
    }

    [Fact]
    public async Task Each_machine_has_its_own_rating()
    {
        (Harness harness, CompareViewModel compare) = await RateValveAsync(null, Harness.TestFile("machine-4711.dcf"));

        compare.CanRateConfigurations.Should().BeTrue();
        compare.Configurations.Select(c => c.Title).Should().Equal(harness.Localizer["Compat_AnyUse"], "machine-4711.dcf");
        RatedConfigurationViewModel machine = compare.Configurations[1];
        (machine.IsFile, machine.IsBreaking, machine.IsToReview).Should().Be((true, true, false));
        machine.VerdictText.Should().StartWith("Breaking: ").And.Contain(" · To review: ");
        machine.ToString().Should().Contain(machine.Title).And.Contain(machine.VerdictText);
        compare.Rows.Single(r => r.Address == "0x2005").ReasonText.Should().Contain(harness.Localizer["Compat_CMP001"], "any use is what is shown first");
        string general = compare.CompatibilityText;

        compare.SelectedConfiguration = machine;

        compare.Rows.Single(r => r.Address == "0x2005").ReasonText.Should().Contain(harness.Localizer["Compat_CMP030"]);
        compare.Rows.Single(r => r.Address == "0x2000").Attributes.Select(a => a.Reason).Should().Contain(harness.Localizer["Compat_CMP034"], "nobody is affected, so nobody is named");
        compare.CompatibilityText.Should().NotBe(general).And.StartWith(harness.Localizer["Compat_NotCompatible"]);

        compare.SelectedConfiguration = null;
        compare.CompatibilityText.Should().Be(general);
    }

    [Fact]
    public async Task A_machine_is_added_once_and_can_be_removed()
    {
        string machine = Harness.TestFile("machine-4711.dcf");
        (Harness harness, CompareViewModel compare) = await RateValveAsync(null, machine);
        await compare.ChooseConfigurationsCommand.ExecuteAsync(null);
        compare.Configurations.Should().HaveCount(2);
        harness.FilePicker.ConfigurationPaths = [];
        await compare.ChooseConfigurationsCommand.ExecuteAsync(null);
        compare.Configurations.Should().HaveCount(2);

        compare.RemoveConfigurationCommand.Execute(null);
        compare.RemoveConfigurationCommand.Execute(compare.Configurations[0]);
        compare.Configurations.Should().HaveCount(2, "any use of the device stays");

        compare.SelectedConfiguration = compare.Configurations[1];
        compare.RemoveConfigurationCommand.Execute(compare.Configurations[1]);
        compare.SelectedConfiguration.Should().BeSameAs(compare.Configurations.Should().ContainSingle().Subject);

        await compare.AddConfigurationsAsync([machine]);
        compare.RemoveConfigurationCommand.Execute(compare.Configurations[1]);
        compare.Configurations.Should().ContainSingle();

        // An open document that has no file yet is not mistaken for the machine.
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.ProductName = "Valve";
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        await compare.AddConfigurationsAsync([machine]);
        compare.Configurations[1].Path.Should().Be(machine);
        compare.Clear();
        await compare.Running;
        compare.Configurations.Should().ContainSingle();
    }

    [Fact]
    public async Task A_file_that_cannot_be_used_says_why()
    {
        (Harness harness, CompareViewModel compare) = await RateValveAsync(null, Path.Join(_files.Directory, "gone.dcf"), Harness.TestFile("valve-1.0.eds"));

        compare.Configurations[1].VerdictText.Should().Contain("gone.dcf");
        compare.Configurations[2].VerdictText.Should().Be(harness.Localizer["Compat_NoConfiguration"]);
        compare.Configurations.Skip(1).Should().OnlyContain(c => c.IsBreaking);

        compare.SelectedConfiguration = compare.Configurations[2];
        compare.CompatibilityText.Should().Be(harness.Localizer["Compat_NoConfiguration"]);
        compare.IsIncompatible.Should().BeTrue();
        compare.Rows.Should().OnlyContain(r => !r.HasImpact);

        harness.Localizer.SetLanguage("de");
        compare.CompatibilityText.Should().Be(harness.Localizer["Compat_NoConfiguration"]);
        compare.Configurations[0].Title.Should().Be(harness.Localizer["Compat_AnyUse"]);
    }

    [Theory]
    [InlineData("VendorNumber")]
    [InlineData("ProductNumber")]
    public async Task A_machine_with_another_device_is_marked(string key)
    {
        string path = MakeMachine("other.dcf", t => System.Text.RegularExpressions.Regex.Replace(t, $"(?m)^{key}=[^\r\n]*", $"{key}=0x7777"));
        (Harness harness, CompareViewModel compare) = await RateValveAsync(null, path);

        compare.SelectedConfiguration = compare.Configurations[1];

        compare.CompatibilityText.Should().EndWith(harness.Localizer["Compat_OtherDevice"]);
    }

    [Fact]
    public async Task An_open_machine_counts_as_it_is_in_the_editor()
    {
        string path = MakeMachine("open.dcf", t => t);
        (Harness harness, CompareViewModel compare) = await RateValveAsync(null, path);
        await harness.Main.OpenFileAsync(path);
        harness.Main.ActiveDocument!.Document.ObjectDictionary.Objects[0x2005].ParameterValue = null;

        await compare.CompareAgainCommand.ExecuteAsync(null);
        compare.SelectedConfiguration = compare.Configurations[1];

        compare.Rows.Single(r => r.Address == "0x2005").ReasonText.Should().Contain(harness.Localizer["Compat_CMP033"]);
    }

    [Fact]
    public async Task Between_configurations_there_are_no_machines_to_ask_about()
    {
        (Harness harness, CompareViewModel compare) = await RateValveAsync(null, Harness.TestFile("machine-4711.dcf"));
        compare.SelectedConfiguration = compare.Configurations[1];
        harness.FilePicker.OpenPath = Harness.TestFile("sample-node.dcf");

        await compare.ChooseRightFileCommand.ExecuteAsync(null);
        compare.CanRateConfigurations.Should().BeFalse();
        compare.HasCompatibility.Should().BeTrue("the sides are still rated for any use");

        await compare.ChooseLeftFileCommand.ExecuteAsync(null);
        compare.CanRateConfigurations.Should().BeFalse();

        compare.RateCompatibility = false;
        await compare.Running;
        compare.SelectedConfiguration = compare.Configurations[0];
        compare.HasCompatibility.Should().BeFalse();
    }

    [Fact]
    public async Task The_report_names_the_machines()
    {
        string target = Path.Join(_files.Directory, "machines.md");
        (Harness harness, CompareViewModel compare) = await RateValveAsync(target, Harness.TestFile("machine-4711.dcf"), Path.Join(_files.Directory, "gone.dcf"));
        compare.SelectedConfiguration = compare.Configurations[1];

        await harness.Main.ExportCompareReportCommand.ExecuteAsync(null);

        File.ReadAllText(target).Should().Contain("**Compatibility:** For machine-4711.dcf: Not compatible").And.Contain("| Configuration | Verdict |").And.Contain("gone.dcf | Not rated: ");
    }

    [Fact]
    public void A_machine_that_was_not_looked_at_yet_is_not_in_the_report()
    {
        var harness = new Harness();
        var machine = new RatedConfigurationViewModel("/machine.dcf", harness.Localizer);

        machine.ForReport().Should().BeNull();
        machine.Assessment.Should().BeNull();
        machine.Summary(harness.Localizer).Should().StartWith(harness.Localizer["Compat_Compatible"]);
    }

    [Fact]
    public async Task The_report_says_what_limits_the_verdict_of_a_machine()
    {
        string target = Path.Join(_files.Directory, "limits.md");
        string other = MakeMachine("other.dcf", t => System.Text.RegularExpressions.Regex.Replace(t, "(?m)^VendorNumber=[^\r\n]*", "VendorNumber=0x7777"));
        string open = MakeMachine("open.dcf", t => t);
        (Harness harness, CompareViewModel compare) = await RateValveAsync(target, Harness.TestFile("valve-1.0.eds"), other, open);
        await harness.Main.OpenFileAsync(open);
        DeviceFieldViewModel name = harness.Main.ActiveDocument!.ProductNameField;
        name.BeginEdit();
        name.EditText = "Another valve";
        name.Commit().Should().BeTrue();
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        await compare.Running;
        await compare.CompareAgainCommand.ExecuteAsync(null);
        compare.SelectedConfiguration = compare.Configurations[1];

        await harness.Main.ExportCompareReportCommand.ExecuteAsync(null);

        File.ReadAllText(target).Should().Contain("**Compatibility:** For valve-1.0.eds: Not rated: the file does not hold")
            .And.Contain("The configuration is of another vendor or product than the left file. |")
            .And.Contain("open.dcf (with unsaved changes) | ");
    }

    [Fact]
    public void Every_rule_impact_and_audience_has_a_text()
    {
        var harness = new Harness();
        string[] keys =
        [
            .. CompatibilityRules.All.Select(r => $"Compat_{r.Id}"),
            "Compat_CMP000",
            .. Enum.GetNames<CompatibilityImpact>().Select(n => $"Compat_Impact_{n}"),
            .. Enum.GetNames<CompatibilityAudience>().Where(n => n != "None").Select(n => $"Compat_Audience_{n}"),
        ];

        keys.Should().OnlyContain(k => harness.Localizer[k].Length > 0 && !harness.Localizer[k].Contains(k));
    }

    [Fact]
    public async Task Comparing_again_rates_the_same_differences_anew()
    {
        // Only the second entry of the mapping differs; whether it is in use, sub-index 0 of both files says.
        string Write(string name, int count, string mapped)
        {
            string path = Path.Join(_files.Directory, name);
            string text = File.ReadAllText(Harness.TestFile("sample-device.eds"));
            File.WriteAllText(path, text + $"""

                [1A00]
                ParameterName=Mapping
                ObjectType=0x9
                SubNumber=3
                [1A00sub0]
                ParameterName=Count
                DataType=0x0005
                AccessType=rw
                DefaultValue={count}
                [1A00sub1]
                ParameterName=First
                DataType=0x0007
                AccessType=rw
                DefaultValue=0x20000010
                [1A00sub2]
                ParameterName=Second
                DataType=0x0007
                AccessType=rw
                DefaultValue={mapped}

                """);
            string withList = File.ReadAllText(path);
            int list = withList.IndexOf("[OptionalObjects]", StringComparison.Ordinal);
            int supported = withList.IndexOf("SupportedObjects=", list, StringComparison.Ordinal) + "SupportedObjects=".Length;
            int end = withList.IndexOfAny(['\r', '\n'], supported);
            int number = int.Parse(withList[supported..end], System.Globalization.CultureInfo.InvariantCulture) + 1;
            File.WriteAllText(path, $"{withList[..supported]}{number}\n{number}=0x1A00{withList[end..]}");
            return path;
        }

        var harness = new Harness();
        CompareViewModel compare = await EnterAsync(harness);
        harness.FilePicker.OpenPath = Write("left.eds", 1, "0x20000010");
        await compare.ChooseLeftFileCommand.ExecuteAsync(null);
        harness.FilePicker.OpenPath = Write("right.eds", 1, "0x20010010");
        await compare.ChooseRightFileCommand.ExecuteAsync(null);
        compare.RateCompatibility = true;
        await compare.Running;
        compare.Rows.Should().ContainSingle().Which.Impact.Should().Be(CompatibilityImpact.Extension);

        Write("left.eds", 2, "0x20000010");
        Write("right.eds", 2, "0x20010010");
        await compare.CompareAgainCommand.ExecuteAsync(null);

        compare.Rows.Should().ContainSingle().Which.Impact.Should().Be(CompatibilityImpact.Breaking);
        compare.IsIncompatible.Should().BeTrue();
    }
}
