using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class UnsavedFindingsTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<Harness> OpenAsync(string testFile = "sample-device.eds", IDeviceDocumentService? documents = null)
    {
        var harness = new Harness(documents: documents);
        await harness.Main.OpenFileAsync(_files.Copy(testFile));
        return harness;
    }

    private static ObjectEntryViewModel Select(Harness harness, ushort index, byte? subIndex = null)
    {
        harness.Document.GoTo(index, subIndex).Should().BeTrue();
        return harness.Document.SelectedEntry!;
    }

    private static void Type(ObjectFieldViewModel field, string text)
    {
        field.BeginEdit();
        field.EditText = text;
        field.Commit().Should().BeTrue();
    }

    // 0x2000 of the sample allows -1000 … 1000.
    private static void ExceedTheLimit(Harness harness) => Type(Select(harness, 0x2000).DefaultValueField, "2000");

    private static string LineOf(DocumentViewModel document, ValidationIssueViewModel issue)
        => document.Source!.Lines[issue.Line!.Value - 1].Text;

    [Fact]
    public async Task A_finding_the_changes_bring_is_marked_counted_and_taken_back_by_undo()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.Issues.Should().BeEmpty();

        ExceedTheLimit(harness);

        ValidationIssueViewModel issue = document.Issues.Should().ContainSingle().Which;
        issue.Code.Should().Be("VAL003");
        issue.IsNewSinceSave.Should().BeTrue();
        document.IssueSummary.Should().Be("1 errors, 0 warnings; new since the last save: 1");
        document.ShowErrors = false;
        document.IssueSummary.Should().EndWith("; new since the last save: 1", "the count does not follow the filter");

        document.Undo();

        document.Issues.Should().BeEmpty();
        document.IssueSummary.Should().Be("No issues found.");
    }

    [Fact]
    public async Task Saving_clears_the_mark_and_keeps_the_finding()
    {
        Harness harness = await OpenAsync();
        ExceedTheLimit(harness);

        await harness.Main.SaveCommand.ExecuteAsync(null);

        ValidationIssueViewModel issue = harness.Document.Issues.Should().ContainSingle().Which;
        issue.IsNewSinceSave.Should().BeFalse();
        harness.Document.IssueSummary.Should().Be("1 errors, 0 warnings");

        // What was saved with it is not new, whatever is changed next; taking the value back and
        // then making it again brings a finding the file no longer lacks.
        Type(Select(harness, 0x1017).NameField, "Heartbeat");
        harness.Document.Issues.Should().ContainSingle().Which.IsNewSinceSave.Should().BeFalse();
        Type(Select(harness, 0x2000).DefaultValueField, "3000");
        harness.Document.Issues.Should().ContainSingle().Which.IsNewSinceSave.Should().BeTrue("the message names another value");
    }

    [Fact]
    public async Task The_source_and_the_lines_of_the_findings_are_those_of_the_text_a_save_would_write()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;
        ExceedTheLimit(harness);
        await harness.Main.SaveCommand.ExecuteAsync(null);
        int saved = document.Issues.Single().Line!.Value;
        document.Source!.IsPreview.Should().BeFalse();

        // Removing an object above moves the line.
        Select(harness, 0x1017);
        document.Run(StructureAction.Remove);

        ValidationIssueViewModel issue = document.Issues.Single();
        issue.Line.Should().BeLessThan(saved);
        issue.IsNewSinceSave.Should().BeFalse("only its line moved");
        LineOf(document, issue).Should().Be("DefaultValue=2000");
        document.Source.IsPreview.Should().BeTrue();
        document.Source.Lines.Select(l => l.Text).Should().NotContain("[1017]");
        document.Source.Lines[issue.Line!.Value - 1].IsError.Should().BeTrue();

        List<int> revealed = [];
        document.SourceRevealRequested += (_, line) => revealed.Add(line);
        document.ChooseIssue(issue);
        revealed.Should().EndWith(issue.Line!.Value);
        document.Source.Lines[document.Source.HighlightedLines.First - 1].Text.Should().Be("[2000]");

        document.Undo();

        document.Source.IsPreview.Should().BeFalse("the document is as it was saved");
        document.Source.Lines.Select(l => l.Text).Should().Contain("[1017]");
        document.Issues.Single().Line.Should().Be(saved);
    }

    [Fact]
    public async Task The_report_of_a_changed_document_lists_what_the_panel_shows()
    {
        Harness harness = await OpenAsync();
        ExceedTheLimit(harness);

        harness.Document.CreateReport("1.0.0", DateTimeOffset.UnixEpoch).Findings
            .Should().Equal(harness.Document.Issues.Select(i => i.ToReportFinding()));
    }

    [Fact]
    public async Task The_saved_state_is_judged_by_the_checks_asked_for_now()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(_files.Copy("sample-device.eds"));
        ExceedTheLimit(harness);
        await harness.Main.SaveCommand.ExecuteAsync(null);
        Type(Select(harness, 0x1017).NameField, "Heartbeat");

        harness.Document.ValidationOptions = harness.Document.ValidationOptions with { CheckProfile = !harness.Document.ValidationOptions.CheckProfile };

        harness.Document.Issues.Where(i => i.Code == "VAL003").Should().ContainSingle().Which.IsNewSinceSave.Should().BeFalse();
    }

    [Fact]
    public async Task A_change_made_while_the_file_is_written_is_new_after_the_save()
    {
        var documents = new ScriptedDocuments();
        Harness harness = await OpenAsync(documents: documents);
        Type(Select(harness, 0x1017).NameField, "Heartbeat");
        var written = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        documents.AfterSave = async () =>
        {
            written.SetResult();
            await release.Task;
        };

        Task save = harness.Main.SaveCommand.ExecuteAsync(null);
        await written.Task;
        ExceedTheLimit(harness);
        release.SetResult();
        await save;

        harness.Document.IsModified.Should().BeTrue();
        harness.Document.Issues.Should().ContainSingle().Which.IsNewSinceSave.Should().BeTrue();
    }

    [Fact]
    public async Task The_text_is_produced_once_for_each_change()
    {
        var documents = new ScriptedDocuments();
        Harness harness = await OpenAsync(documents: documents);
        documents.PendingTexts.Should().Be(0, "an unchanged file is its own text");

        ObjectFieldViewModel field = Select(harness, 0x2000).DefaultValueField;
        field.BeginEdit();
        field.EditText = "2000";
        documents.PendingTexts.Should().Be(0, "typed text is not a change yet");
        field.Commit();
        documents.PendingTexts.Should().Be(1);

        harness.Document.Validate();
        documents.PendingTexts.Should().Be(1);
    }

    [Fact]
    public async Task A_change_the_library_cannot_write_is_announced_and_the_last_text_stays()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;
        ExceedTheLimit(harness);
        string[] shown = [.. document.Source!.Lines.Select(l => l.Text)];

        // A control character, as it can come with pasted text.
        Type(Select(harness, 0x1017).NameField, "Heart\u0001beat");

        document.HasSaveNotice.Should().BeTrue();
        document.SaveNotice.Should().StartWith("These changes cannot be saved as they are: ").And.Contain("U+0001");
        document.Source.Lines.Select(l => l.Text).Should().Equal(shown);
        document.Source.IsBehindEdits.Should().BeTrue();
        document.Source.IsPreview.Should().BeFalse();
        document.Issues.Should().Contain(i => i.Code == "VAL003", "the findings of the last text stay");
        harness.Main.CanSave.Should().BeTrue("the user decides");

        document.Undo();

        document.HasSaveNotice.Should().BeFalse();
        document.Source.IsBehindEdits.Should().BeFalse();
        document.Source.IsPreview.Should().BeTrue();
    }

    [Fact]
    public async Task A_document_without_the_text_it_was_read_from_says_so_changed_or_not()
    {
        // As a first save leaves a document whose file could not be read back.
        var documents = new ScriptedDocuments
        {
            AfterOpen = opened => DeviceDocument.ForDataSheet(opened.FilePath!, opened.Format, opened.DataSheet!),
        };
        Harness harness = await OpenAsync(documents: documents);
        DocumentViewModel document = harness.Document;

        document.ShowSource = true;
        document.IsModified.Should().BeFalse();
        document.Source!.IsPreview.Should().BeFalse("no save would write this text");
        document.SaveNotice.Should().Be(
            "These changes cannot be saved as they are: the file was saved but could not be read back. Close it and open it again.");

        Type(Select(harness, 0x1017).NameField, "Heartbeat");
        document.HasSaveNotice.Should().BeTrue();
        document.Source.IsPreview.Should().BeFalse();
        document.Undo();

        document.IsModified.Should().BeFalse();
        document.HasSaveNotice.Should().BeTrue("the document still cannot be updated");
    }

    [Fact]
    public async Task A_character_the_file_cannot_store_is_announced_in_the_language_chosen()
    {
        Harness harness = await OpenAsync("roundtrip/latin1.eds");
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;
        ObjectEntryViewModel entry = document.Entries[0];
        document.GoTo(entry);

        Type(entry.NameField, "\u0394");

        document.SaveNotice.Should().StartWith("These changes cannot be saved as they are: the file’s character set cannot store a character.");
        document.Source!.Lines.Select(l => l.Text).Should().Contain("ParameterName=\u0394", "the text can be shown, only not written");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        document.SaveNotice.Should().StartWith("Diese Änderungen lassen sich so nicht speichern: ");
    }

    [Fact]
    public void A_new_document_has_no_saved_state_to_compare_with()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.ProductName = "Valve";
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        Type(Select(harness, 0x1000).NameField, new string('x', 300));

        harness.Document.Issues.Should().NotBeEmpty().And.OnlyContain(i => !i.IsNewSinceSave);
        harness.Document.IssueSummary.Should().NotContain("new since");
    }
}
