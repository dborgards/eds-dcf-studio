using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Repairing a finding from the problems panel: one step of the history, under the same rules as other changes.</summary>
public sealed class QuickFixCommandTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<Harness> OpenAsync(params (string Old, string New)[] changes)
    {
        string path = _files.Copy("sample-device.eds");
        string text = (await File.ReadAllTextAsync(path)).ReplaceLineEndings("\n");
        foreach ((string old, string replacement) in changes)
        {
            text.Should().Contain(old);
            text = text.Replace(old, replacement, StringComparison.Ordinal);
        }

        await File.WriteAllTextAsync(path, text);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        return harness;
    }

    private Task<Harness> OpenWrongSubNumberAsync() => OpenAsync(("SubNumber=3", "SubNumber=5"));

    private static ValidationIssueViewModel Issue(Harness harness, string code)
        => harness.Document.Issues.Single(i => i.Code == code);

    [Fact]
    public async Task A_fix_looked_for_while_the_document_was_locked_is_offered_when_it_is_released()
    {
        Harness harness = await OpenWrongSubNumberAsync();
        ValidationIssueViewModel issue = Issue(harness, "OBJ006");
        harness.Document.SetLocked(true);
        issue.HasFix.Should().BeFalse();

        harness.Document.SetLocked(false);

        issue.HasFix.Should().BeTrue();
        issue.ApplyFixCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task A_fix_does_nothing_while_the_document_is_locked()
    {
        Harness harness = await OpenWrongSubNumberAsync();
        ValidationIssueViewModel issue = Issue(harness, "OBJ006");
        harness.Document.SetLocked(true);

        issue.ApplyFixCommand.Execute(null);

        harness.Document.History.Position.Should().Be(0);
        Issue(harness, "OBJ006").Should().BeSameAs(issue);
    }

    [Fact]
    public async Task A_finding_with_a_fix_says_what_it_will_do_in_the_language_of_the_interface()
    {
        Harness harness = await OpenWrongSubNumberAsync();
        ValidationIssueViewModel issue = Issue(harness, "OBJ006");

        issue.HasFix.Should().BeTrue();
        issue.ApplyFixCommand.CanExecute(null).Should().BeTrue();
        issue.FixLabel.Should().Be("Set SubNumber of 0x1018 to 3");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        issue.FixLabel.Should().Be("SubNumber von 0x1018 auf 3 setzen");
    }

    [Theory]
    [InlineData("LST004", "SupportedObjects=3\n1=0x1017", "SupportedObjects=4\n4=0x2000\n1=0x1017", "List 0x2000 only once, in ManufacturerObjects")]
    [InlineData("LST007", "SupportedObjects=1\n1=0x2000", "SupportedObjects=2\n1=0x2000\n2=0x6040", "Move 0x6040 to OptionalObjects")]
    [InlineData("OBJ007", "DefaultValue=2\n", "DefaultValue=1\n", "Set DefaultValue of 0x1018:00 to 2")]
    public async Task The_label_names_the_concrete_values(string code, string old, string replacement, string label)
    {
        // The object moved by LST007 must not stay in its old list as well.
        (string, string)[] changes = code == "LST007"
            ? [(old, replacement), ("SupportedObjects=3\n1=0x1017\n2=0x6000\n3=0x6040", "SupportedObjects=2\n1=0x1017\n2=0x6000")]
            : [(old, replacement)];
        Harness harness = await OpenAsync(changes);

        Issue(harness, code).FixLabel.Should().Be(label);
    }

    [Fact]
    public async Task Applying_is_one_step_that_selects_the_object_and_can_be_taken_back()
    {
        Harness harness = await OpenWrongSubNumberAsync();
        ValidationIssueViewModel issue = Issue(harness, "OBJ006");
        harness.Document.GoTo(0x1017, null).Should().BeTrue();

        issue.ApplyFixCommand.Execute(null);

        harness.Document.History.Position.Should().Be(1);
        harness.Main.UndoText.Should().Be("Undo: Set SubNumber of 0x1018 to 3");
        harness.Document.Issues.Should().BeEmpty("the finding has left the list");
        harness.Document.IssueSummary.Should().Be("No issues found.");
        harness.Document.SelectedIssue.Should().BeNull();
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1018");
        harness.Document.IsModified.Should().BeTrue();

        harness.Main.UndoCommand.Execute(null);

        harness.Document.IsModified.Should().BeFalse();
        Issue(harness, "OBJ006").IsNewSinceSave.Should().BeFalse("it was there when the file was opened");
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1018");

        harness.Main.RedoCommand.Execute(null);

        harness.Document.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task A_finding_brought_by_an_edit_is_new_and_its_fix_takes_it_and_the_mark_away()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1018, 0).Should().BeTrue();
        ObjectEntryViewModel zero = harness.Document.SelectedEntry!;
        zero.DefaultValueField.BeginEdit();
        zero.DefaultValueField.EditText = "1";
        zero.DefaultValueField.Commit();
        ValidationIssueViewModel issue = Issue(harness, "OBJ007");
        issue.IsNewSinceSave.Should().BeTrue();

        issue.ApplyFixCommand.Execute(null);

        harness.Document.Issues.Should().BeEmpty();
        harness.Document.IssueSummary.Should().Be("No issues found.");
        harness.Document.History.Position.Should().Be(2);
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1018:00");
        zero.DefaultValue.Should().Be("2");
    }

    [Fact]
    public async Task Typed_text_that_is_not_valid_stops_the_fix()
    {
        Harness harness = await OpenWrongSubNumberAsync();
        ValidationIssueViewModel issue = Issue(harness, "OBJ006");
        harness.Document.GoTo(0x1017, null).Should().BeTrue();
        ObjectEntryViewModel entry = harness.Document.SelectedEntry!;
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "no number";

        issue.ApplyFixCommand.Execute(null);

        harness.Document.History.Position.Should().Be(0);
        entry.DefaultValueField.IsEditing.Should().BeTrue();
        harness.Document.Issues.Should().Contain(i => i.Code == "OBJ006");
    }

    [Fact]
    public async Task Typed_text_is_applied_first_and_the_structure_form_closes()
    {
        Harness harness = await OpenWrongSubNumberAsync();
        ValidationIssueViewModel issue = Issue(harness, "OBJ006");
        harness.Main.AddObjectCommand.Execute(null);
        harness.Document.GoTo(0x1017, null).Should().BeTrue();
        ObjectEntryViewModel entry = harness.Document.SelectedEntry!;
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "100";
        issue.HasFix.Should().BeTrue();

        issue.ApplyFixCommand.Execute(null);

        harness.Document.History.Position.Should().Be(2);
        harness.Document.StructureForm.Should().BeNull();
        entry.DefaultValue.Should().Be("100");
        harness.Document.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task A_locked_document_offers_no_fix()
    {
        Harness harness = await OpenWrongSubNumberAsync();
        harness.Document.History.IsEditable = false;
        harness.Document.Validate();

        ValidationIssueViewModel issue = Issue(harness, "OBJ006");

        issue.HasFix.Should().BeFalse();
        issue.FixLabel.Should().BeNull();
        issue.ApplyFixCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task A_finding_without_an_obvious_repair_has_none()
    {
        Harness harness = await OpenAsync(("HighLimit=1000", "HighLimit=-1"));

        harness.Document.Issues.Should().NotBeEmpty().And.OnlyContain(i => !i.HasFix);
    }
}
