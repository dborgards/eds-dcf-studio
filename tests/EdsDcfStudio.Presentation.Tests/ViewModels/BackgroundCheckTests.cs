using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>An edit of a large file does not wait for the check that follows it (ADR 0031).</summary>
public sealed class BackgroundCheckTests : IDisposable
{
    private const string Checking = "Checking…";

    private readonly TempFiles _files = new();
    private readonly ScriptedDocuments _documents = new();
    private readonly ManualResetEventSlim _started = new();
    private readonly ManualResetEventSlim _goOn = new();

    public void Dispose()
    {
        _files.Dispose();
        _started.Dispose();
        _goOn.Dispose();
    }

    // Every file counts as a large one.
    private async Task<Harness> OpenAsync(string file = "sample-device.eds")
    {
        var harness = new Harness(documents: _documents);
        await harness.Main.OpenFileAsync(_files.Copy(file));
        harness.Document.BackgroundCheckFrom = 0;
        return harness;
    }

    // The next check stops before it validates, until Release.
    private void HoldNextCheck(Action? then = null) => _documents.BeforeValidation = () =>
    {
        _documents.BeforeValidation = null;
        _started.Set();
        _goOn.Wait(TimeSpan.FromSeconds(30)).Should().BeTrue();
        then?.Invoke();
    };

    private void WaitUntilHeld() => _started.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).Should().BeTrue();

    private static void SetSubIndexCount(Harness harness, string value)
    {
        harness.Document.GoTo(0x1018, 0).Should().BeTrue();
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = value;
        field.Commit().Should().BeTrue();
    }

    private static void Rename(Harness harness, ushort index, string name)
    {
        harness.Document.GoTo(index, null).Should().BeTrue();
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.NameField;
        field.BeginEdit();
        field.EditText = name;
        field.Commit().Should().BeTrue();
    }

    private static string?[] Codes(Harness harness) => [.. harness.Document.Issues.Select(i => i.Code)];

    [Theory]
    [InlineData("sample-device.eds")]
    [InlineData("pressure-valve.xdd")]
    public async Task The_findings_follow_the_edit_and_are_those_of_an_immediate_check(string file)
    {
        Harness harness = await OpenAsync(file);
        string?[] before = Codes(harness);
        HoldNextCheck();

        SetSubIndexCount(harness, "1");
        WaitUntilHeld();

        harness.Document.IsModified.Should().BeTrue();
        harness.Document.IssueSummary.Should().Be(Checking);
        Codes(harness).Should().Equal(before);

        _goOn.Set();
        await harness.Document.EditsChecked;

        harness.Document.IssueSummary.Should().NotBe(Checking);
        string?[] followed = Codes(harness);
        harness.Document.Validate();
        Codes(harness).Should().Equal(followed);
    }

    [Fact]
    public async Task The_new_finding_is_marked_and_leaves_with_the_undo()
    {
        Harness harness = await OpenAsync();

        SetSubIndexCount(harness, "1");
        await harness.Document.EditsChecked;
        harness.Document.Issues.Single(i => i.Code == "OBJ007").IsNewSinceSave.Should().BeTrue();

        harness.Main.UndoCommand.Execute(null);
        await harness.Document.EditsChecked;
        harness.Document.Issues.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Edits_made_during_a_check_get_one_check_together(bool theFirstFails)
    {
        Harness harness = await OpenAsync();
        int before = _documents.Validations;
        HoldNextCheck(theFirstFails ? () => throw new InvalidOperationException("The model changed while it was read.") : null);

        SetSubIndexCount(harness, "1");
        WaitUntilHeld();
        SetSubIndexCount(harness, "3");
        SetSubIndexCount(harness, "2");
        Task check = harness.Document.EditsChecked;
        _goOn.Set();
        await check;

        harness.Document.Issues.Should().BeEmpty("the last edit put the value right");
        harness.Document.IssueSummary.Should().NotBe(Checking);
        (_documents.Validations - before).Should().Be(2);
    }

    [Fact]
    public async Task What_needs_the_findings_does_not_wait_and_the_late_result_is_dropped()
    {
        Harness harness = await OpenAsync();
        HoldNextCheck();
        SetSubIndexCount(harness, "1");
        WaitUntilHeld();

        harness.Document.CreateReport("1.0.0", DateTimeOffset.UnixEpoch).Findings.Should().Contain(f => f.Code == "OBJ007");
        IReadOnlyList<ValidationIssueViewModel> reported = harness.Document.Issues;
        _goOn.Set();
        await harness.Document.EditsChecked;

        harness.Document.Issues.Should().BeSameAs(reported);
    }

    [Fact]
    public async Task A_fix_is_sought_in_the_findings_of_now()
    {
        Harness harness = await OpenAsync();
        SetSubIndexCount(harness, "1");
        await harness.Document.EditsChecked;
        ValidationIssueViewModel issue = harness.Document.Issues.Single(i => i.Code == "OBJ007");
        issue.HasFix.Should().BeTrue();
        HoldNextCheck();
        SetSubIndexCount(harness, "2");
        WaitUntilHeld();
        int position = harness.Document.History.Position;

        issue.ApplyFixCommand.Execute(null);

        harness.Document.History.Position.Should().Be(position, "the edit repaired it already");
        harness.Document.Issues.Should().BeEmpty();
        _goOn.Set();
        await harness.Document.EditsChecked;
    }

    [Fact]
    public async Task A_check_that_read_the_date_of_a_failed_save_starts_again()
    {
        Harness harness = await OpenAsync();
        string date = harness.Document.Document.FileInfo.ModificationDate;
        harness.Document.Document.FileInfo.ModificationDate = "01-01-2000";
        HoldNextCheck();
        SetSubIndexCount(harness, "1");
        WaitUntilHeld();
        harness.Document.Document.FileInfo.ModificationDate = date;

        harness.Document.SaveFailed();
        _goOn.Set();
        await harness.Document.EditsChecked;

        harness.Document.ShowSource = true;
        harness.Document.Source!.Lines.Should().NotContain(l => l.Text.Contains("01-01-2000", StringComparison.Ordinal));
    }

    // To offer a fix it is made on the model and taken back, which no edit tells of.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_check_starts_again_when_a_fix_was_tried_meanwhile(bool theFirstFails)
    {
        Harness harness = await OpenAsync();
        SetSubIndexCount(harness, "1");
        await harness.Document.EditsChecked;
        ValidationIssueViewModel issue = harness.Document.Issues.Single(i => i.Code == "OBJ007");
        int before = _documents.Validations;
        HoldNextCheck(theFirstFails ? () => throw new InvalidOperationException("The model changed while it was read.") : null);
        Rename(harness, 0x1017, "Heartbeat");
        WaitUntilHeld();

        issue.HasFix.Should().BeTrue();
        _goOn.Set();
        await harness.Document.EditsChecked;

        (_documents.Validations - before).Should().Be(3, "the check, the trial of the fix and the check again");
        harness.Document.Issues.Should().ContainSingle(i => i.Code == "OBJ007");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_finding_shown_in_the_source_is_at_its_line_of_now(bool itIsRepaired)
    {
        Harness harness = await OpenAsync();
        SetSubIndexCount(harness, "1");
        await harness.Document.EditsChecked;
        ValidationIssueViewModel issue = harness.Document.Issues.Single(i => i.Code == "OBJ007");
        harness.Document.SelectedIssue = issue;
        HoldNextCheck();
        if (itIsRepaired)
        {
            SetSubIndexCount(harness, "2");
        }
        else
        {
            // One line more, before that of the finding.
            harness.Document.GoTo(0x1000, null).Should().BeTrue();
            ObjectFieldViewModel limit = harness.Document.SelectedEntry!.LowLimitField;
            limit.BeginEdit();
            limit.EditText = "0";
            limit.Commit().Should().BeTrue();
        }

        WaitUntilHeld();
        harness.Document.SelectedIssue = null;
        harness.Document.ShowIssueInSource();
        harness.Document.ShowSource.Should().BeFalse("no finding is selected");
        harness.Document.SelectedIssue = issue;

        harness.Document.ShowIssueInSource();

        if (itIsRepaired)
        {
            harness.Document.SelectedIssue.Should().BeNull();
            harness.Document.ShowSource.Should().BeFalse();
        }
        else
        {
            ValidationIssueViewModel now = harness.Document.SelectedIssue!;
            now.Line.Should().Be(issue.Line + 1);
            harness.Document.Source!.SelectedLine!.Number.Should().Be(now.Line);
        }

        _goOn.Set();
        await harness.Document.EditsChecked;
    }

    // Making the text of such a document changes the model for a moment.
    [Fact]
    public async Task A_new_XDD_that_could_not_keep_everything_is_checked_with_the_edit()
    {
        DeviceDocument created = _documents.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia401"), new NewDeviceOptions("Vendor", "Product", "Code"));
        ushort index = created.ObjectDictionary.OptionalObjects.First(i => i >= 0x6000);
        created.ObjectDictionary.Objects[index].SubObjects[1].AccessType = AccessType.ReadWriteOutput;
        DeviceDocument saved = await _documents.SaveAsync(created, Path.Join(_files.Directory, "new.xdd"), TestContext.Current.CancellationToken);
        var harness = new Harness();
        var document = new DocumentViewModel(saved, _documents, harness.Localizer, harness.Clipboard) { BackgroundCheckFrom = 0 };
        document.GoTo(0x1000, null).Should().BeTrue();
        int before = _documents.Validations;

        ObjectFieldViewModel name = document.SelectedEntry!.NameField;
        name.BeginEdit();
        name.EditText = "Type";
        name.Commit().Should().BeTrue();

        _documents.Validations.Should().Be(before + 1);
        document.IssueSummary.Should().NotBe(Checking);
        saved.LeavesModelAlone.Should().BeFalse();
    }
}
