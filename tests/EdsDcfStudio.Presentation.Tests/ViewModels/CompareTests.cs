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

        harness.Main.ExportCompareReportCommand.CanExecute(null).Should().BeTrue();
        await harness.Main.ExportCompareReportCommand.ExecuteAsync(null);

        string text = File.ReadAllText(target);
        text.Should().Contain(expected).And.Contain("777").And.Contain("descriptive text").And.NotContain("ProductName");
        harness.FilePicker.SuggestedReportName.Should().Be("sample-device-revision-comparison");
        harness.FilePicker.OfferedReportFormats.Should().Equal(ReportFormat.Html, ReportFormat.Markdown);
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
        harness.Main.StatusText.Should().Be($"Report not written: {fileName} must end in .html or .md");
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
