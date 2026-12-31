using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class MigrationTests : IDisposable
{
    private const string Old = "valve-1.0.eds", New = "valve-2.0.eds", Dcf = "machine-4711.dcf";

    private readonly TempFiles _files = new();
    private readonly ScriptedDocuments _documents = new();
    private readonly Harness _harness;

    public MigrationTests() => _harness = new Harness(documents: _documents);

    public void Dispose() => _files.Dispose();

    private MigrationViewModel Migration => _harness.Main.Migration;

    // A copy, so that a test can put rules beside it.
    private string Take(string name, Func<string, string>? change = null, string? into = null)
    {
        string path = Path.Join(into ?? _files.Directory, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string text = File.ReadAllText(Harness.TestFile(name));
        File.WriteAllText(path, change?.Invoke(text) ?? text);
        return path;
    }

    private async Task ChooseAsync(MigrationSideViewModel side, string path)
    {
        _harness.FilePicker.OpenPath = path;
        await side.ChooseFileCommand.ExecuteAsync(null);
        await Migration.Running;
    }

    private async Task EnterAsync()
    {
        _harness.Main.SwitchViewCommand.Execute(ShellView.Migration);
        await Migration.Running;
    }

    private async Task StartAsync(bool withOld = true)
    {
        if (withOld)
        {
            Take(Old);
        }

        await _harness.Main.OpenFileAsync(Take(Dcf));
        _harness.Main.MigrateDcfCommand.Execute(null);
        await ChooseAsync(Migration.NewSheet, Take(New));
        Migration.ErrorText.Should().BeEmpty();
        Migration.HasResult.Should().BeTrue();
    }

    private MigrationRowViewModel Row(string address) => Migration.Rows.Single(r => r.Address.StartsWith(address, StringComparison.Ordinal));

    private void Select(params string[] addresses) => Migration.SelectedRows = [.. addresses.Select(Row)];

    private async Task ApplyAsync(string address, Action<MigrationRuleFormViewModel> fill)
    {
        Select(address);
        fill(Migration.RuleForm!);
        await Migration.RuleForm!.ApplyCommand.ExecuteAsync(null);
        await Migration.Running;
    }

    [Fact]
    public async Task Without_files_the_view_asks_for_them()
    {
        await EnterAsync();

        _harness.Main.IsShowingMigration.Should().BeTrue();
        _harness.Main.MigrationRailTooltip.Should().StartWith("Migration (").And.EndWith("4)");
        Migration.ShowPrompt.Should().BeTrue();
        Migration.ShowNoRows.Should().BeFalse();
        Migration.SummaryText.Should().BeEmpty();
        Migration.RulesText.Should().Be("No migration rules");
        Migration.CreateCommand.CanExecute(null).Should().BeFalse();
        _harness.Main.CloseDocumentCommand.CanExecute(null).Should().BeFalse();
        _harness.Main.ExportMigrationReportCommand.CanExecute(null).Should().BeFalse();
        await _harness.Main.ExportMigrationReportCommand.ExecuteAsync(null);
        _harness.FilePicker.SuggestedReportName.Should().BeNull();
    }

    [Fact]
    public async Task The_DCF_in_front_brings_the_EDS_it_was_made_from()
    {
        await StartAsync();

        Migration.Configuration.Selected!.Title.Should().Be(Dcf);
        Migration.OldSheet.Selected!.Title.Should().Be(Old);
        Migration.HasNote.Should().BeFalse();
        Migration.HasError.Should().BeFalse();
        Migration.ShowPrompt.Should().BeFalse();
        _harness.Main.ExportMigrationReportCommand.CanExecute(null).Should().BeTrue();
        Migration.DecisionsText.Should().Be("To decide: 4");
        Migration.LostText.Should().Be("Lost: 2");
        Migration.NewText.Should().Be("New: 2");
        Migration.ByRuleText.Should().Be("Adapted: 0");
        Migration.UnchangedText.Should().StartWith("Taken over: ");
        Migration.SummaryText.Should().Be("Open decisions: 4");

        MigrationRowViewModel ramp = Row("0x2001");
        (ramp.OutcomeText, ramp.Name, ramp.ReasonText, ramp.OldValue, ramp.NewValue).Should().Be(("Default changed", "Ramp time", "Default: 100 → 150", "100", "?"));
        ramp.IsOpen.Should().BeTrue();
        ramp.ToString().Should().Contain("Default changed").And.Contain("Ramp time").And.Contain("Open");
        Row("0x2002").ReasonText.Should().StartWith("Allowed: ");
        Row("0x2004").ReasonText.Should().Be("INTEGER16 → UNSIGNED8");
        MigrationRowViewModel lost = Row("0x2005");
        (lost.IsLost, lost.HasReason, lost.NewValue, lost.NewDefault, lost.DecisionText).Should().Be((true, false, "–", "–", ""));
        MigrationRowViewModel added = Row("0x2007");
        (added.OldValue, added.NewValue, added.IsOpen, added.IsDecided).Should().Be(("–", "1", false, false));
    }

    [Fact]
    public async Task The_filter_shows_what_is_asked_for()
    {
        await StartAsync();
        Migration.SelectedRow = Row("0x2005");
        (Migration.CanDecide, Migration.CanKeep, Migration.KeptValue).Should().Be((false, false, ""));

        Migration.ShowDecisions = false;
        Migration.ShowNew = false;
        Migration.ShowByRule = false;
        Migration.Rows.Should().OnlyContain(r => r.IsLost);
        Migration.SelectedRow!.Address.Should().StartWith("0x2005", "the choice survives");

        Migration.ShowLost = false;
        Migration.ShowNoRows.Should().BeTrue();
        Migration.SelectedRow.Should().BeNull();

        Migration.ShowUnchanged = true;
        Migration.Rows.Should().OnlyContain(r => r.Item.Outcome == MigrationOutcome.Unchanged);
        Row("0x2003").NewValue.Should().Be("3");

        Migration.ShowNew = true;
        Migration.SelectedRow = Row("0x2007");
        Migration.ShowLost = true;
        Migration.SelectedRow!.Address.Should().StartWith("0x2007", "one that is only in the new version is found again as well");
    }

    [Fact]
    public async Task Decisions_make_the_new_DCF()
    {
        await StartAsync();
        Migration.CreateCommand.CanExecute(null).Should().BeFalse();
        Migration.HasSelection.Should().BeFalse();

        Select("0x2001", "0x2002", "0x2004", "0x2005");
        (Migration.HasSelection, Migration.HasSeveral, Migration.CanDecide, Migration.CanKeep, Migration.CanTypeOther, Migration.HasRuleForm, Migration.IsMapping)
            .Should().Be((true, true, true, true, false, false, false));
        Migration.SelectionText.Should().Be("Selected: 3");
        Migration.KeptValue.Should().BeEmpty();
        Migration.KeepCommand.Execute(null);
        Migration.SummaryText.Should().Be("Open decisions: 2", "-12 is no UNSIGNED8, and the mapping was not chosen");
        Row("0x2001").DecisionText.Should().Be("Old value kept");
        Row("0x2001").IsDecided.Should().BeTrue();

        Select("0x2002");
        Migration.KeptValue.Should().Be("800");
        Migration.TakeDefaultCommand.Execute(null);
        (Row("0x2002").DecisionText, Row("0x2002").NewValue).Should().Be(("New default taken", "500"));

        Select("0x1A00:01");
        Migration.IsMapping.Should().BeFalse("only one entry differs, and it is broken by itself");
        Migration.TakeDefaultCommand.Execute(null);

        Select("0x2004");
        Migration.CanKeep.Should().BeFalse();
        Migration.CanTypeOther.Should().BeTrue();
        Migration.OtherText = "300";
        Migration.TakeOtherCommand.Execute(null);
        Migration.HasOtherError.Should().BeTrue();
        Migration.OtherText = " ";
        Migration.TakeOtherCommand.Execute(null);
        Migration.OtherError.Should().Be("Enter a value.");
        Migration.OtherText = "12";
        Migration.TakeOtherCommand.Execute(null);
        Migration.HasOtherError.Should().BeFalse();
        (Row("0x2004").DecisionText, Row("0x2004").NewValue).Should().Be(("Other value", "12"));
        Migration.SummaryText.Should().Be("Everything is decided. The new file can be created.");

        Migration.CreateCommand.Execute(null);

        DocumentViewModel made = _harness.Main.ActiveDocument!;
        _harness.Main.IsShowingDocuments.Should().BeTrue();
        (made.Title, made.IsNew, made.Document.Format).Should().Be(("machine-4711-migrated.dcf", true, DeviceDescriptionFormat.Dcf));
        _harness.Main.StatusText.Should().Be("machine-4711-migrated.dcf created from machine-4711.dcf. Save it to keep it.");
        made.Document.ObjectDictionary.Objects[0x2004].ParameterValue.Should().Be("12");
        made.Document.ObjectDictionary.Objects[0x2001].ParameterValue.Should().Be("100");
    }

    [Fact]
    public async Task A_rule_is_written_beside_the_new_EDS_and_applies_at_once()
    {
        await StartAsync();
        string beside = Path.Join(_files.Directory, "valve-2.0.migration.json");
        await ApplyAsync("0x2005", f => f.MovedTo = "0x2007");
        _harness.FilePicker.SuggestedRulesPath.Should().Be(beside);
        File.Exists(beside).Should().BeFalse("the dialog was cancelled");

        _harness.FilePicker.RulesLocation = beside;
        Migration.ShowUnchanged = true;
        await ApplyAsync("0x2000", f => (f.Factor, f.Note) = ("10", "Now in 0.1 bar"));

        MigrationRowViewModel pressure = Row("0x2000");
        (pressure.OutcomeText, pressure.NewValue, pressure.ReasonText).Should().Be(("By rule", "2800", "Now in 0.1 bar"));
        Migration.ByRuleText.Should().Be("Adapted: 1");
        Migration.RulesText.Should().Be("Rules: valve-2.0.migration.json (1)");

        await ApplyAsync("0x2100:02", f => f.MovedTo = "2200:2");
        Row("0x2100:02").Address.Should().Be("0x2100:02 → 0x2200:02");
        MigrationRuleFile.Read(beside).Should().HaveCount(2);
        Row("0x1A00:01").IsOpen.Should().BeTrue("the pressure itself, 0x2100:01, has no rule yet");

        Select("0x2000");
        MigrationRuleFormViewModel form = Migration.RuleForm!;
        (form.HasRule, form.Factor, form.Offset, form.MovedTo, form.Values, form.Note).Should().Be((true, "10", "", "", "", "Now in 0.1 bar"));
        await form.RemoveCommand.ExecuteAsync(null);
        await Migration.Running;
        Row("0x2000").OutcomeText.Should().NotBe("By rule");
        MigrationRuleFile.Read(beside).Should().ContainSingle();
    }

    [Fact]
    public async Task Rules_beside_the_new_EDS_are_found_and_others_can_be_opened()
    {
        string beside = Path.Join(_files.Directory, "valve-2.0.migration.json");
        await MigrationRuleFile.PutAsync(beside, new MigrationRule(new(0x2003, 0), new(0x2007, 0), 1.5m, -2, [new("3", "5"), new("4", "6")]));
        await StartAsync();
        Migration.RulesPath.Should().Be(beside);
        Select("0x2003:00 →");
        MigrationRuleFormViewModel form = Migration.RuleForm!;
        (form.MovedTo, form.Factor, form.Offset, form.Values).Should().Be(("0x2007:00", "1.5", "-2", "3=5; 4=6"));

        string other = Path.Join(_files.Directory, "other.json");
        await MigrationRuleFile.PutAsync(other, new MigrationRule(new(0x2005, 0), new(0x2007, 0), null, null, []));
        await Migration.ChooseRulesCommand.ExecuteAsync(null);
        Migration.RulesPath.Should().Be(beside, "the dialog was cancelled");
        _harness.FilePicker.RulesPath = other;
        await Migration.ChooseRulesCommand.ExecuteAsync(null);
        Migration.RulesPath.Should().Be(other);

        File.WriteAllText(other, "[]");
        await EnterAsync();
        _harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        await EnterAsync();
        Migration.ErrorText.Should().StartWith("The rules in other.json cannot be used: ");
        Migration.ShowPrompt.Should().BeFalse();
    }

    [Fact]
    public async Task A_rule_that_contradicts_another_is_not_written()
    {
        await StartAsync();
        _harness.FilePicker.RulesLocation = Path.Join(_files.Directory, "valve.migration.json");
        Migration.ShowUnchanged = true;
        await ApplyAsync("0x2005", f => f.MovedTo = "0x2007");

        await ApplyAsync("0x2003", f => f.MovedTo = "0x2007");

        _harness.Main.StatusText.Should().StartWith("The rule was not written to valve.migration.json: ");
        MigrationRuleFile.Read(Migration.RulesPath!).Should().ContainSingle();
    }

    [Fact]
    public async Task A_rule_form_says_what_is_wrong()
    {
        await StartAsync();
        Select("0x2005");
        MigrationRuleFormViewModel form = Migration.RuleForm!;
        form.Title.Should().Be("Rule for 0x2005:00");
        form.Factor = "x";
        form.HasError.Should().BeFalse("nothing was applied yet");

        await form.ApplyCommand.ExecuteAsync(null);
        form.Error.Should().Contain("must be numbers");
        form.Factor = "0";
        form.Error.Should().Contain("must be numbers");
        form.Factor = "0,1";
        form.HasError.Should().BeFalse();
        form.Offset = "1.x";
        form.Error.Should().Contain("must be numbers");
        form.Offset = string.Empty;
        form.MovedTo = "there";
        form.Error.Should().Contain("0x2200:03");
        form.MovedTo = string.Empty;
        foreach (string wrong in new[] { "3", "=5", "3=", "1=2=3" })
        {
            form.Values = wrong;
            form.Error.Should().Contain("3=5");
        }

        form.Values = "1=2;";
        form.HasError.Should().BeFalse();
        (form.Values, form.Factor) = (string.Empty, string.Empty);
        form.Error.Should().StartWith("Say what changed");

        _harness.Settings.SelectedLanguage = _harness.Settings.Languages.Single(l => l.Tag == "de");
        form.Error.Should().StartWith("Gib an");
        form.Title.Should().Be("Regel für 0x2005:00");
        Migration.SummaryText.Should().StartWith("Offene Entscheidungen");
        Row("0x2005").OutcomeText.Should().Be("Entfallen");
    }

    [Fact]
    public async Task Decisions_stay_while_the_question_is_the_same()
    {
        await StartAsync();
        Select("0x2001", "0x2002");
        Migration.KeepCommand.Execute(null);

        _harness.FilePicker.RulesLocation = Path.Join(_files.Directory, "valve.migration.json");
        await ApplyAsync("0x2001", f => f.Factor = "2");

        Row("0x2001").IsOpen.Should().BeTrue("the rule makes it another value");
        Row("0x2002").IsDecided.Should().BeTrue();
        Select("0x2001");
        Migration.KeepCommand.Execute(null);
        await ApplyAsync("0x2001", f => f.Factor = "1.5");
        Row("0x2001").OutcomeText.Should().Be("By rule", "150 is the new default: there is nothing left to decide");

        // An error in between does not cost them.
        string sheet = Migration.NewSheet.Selected!.Path;
        await ChooseAsync(Migration.NewSheet, Path.Join(_files.Directory, "gone.eds"));
        Migration.HasError.Should().BeTrue();
        await ChooseAsync(Migration.NewSheet, sheet);
        Row("0x2002").IsDecided.Should().BeTrue();

        // Another node, other decisions.
        await ChooseAsync(Migration.Configuration, Take(Dcf, into: Path.Join(_files.Directory, "second")));
        Row("0x2002").IsOpen.Should().BeTrue();
    }

    // The first entry is the same in both, so only the number of entries is open.
    [Fact]
    public async Task No_other_value_can_be_typed_where_only_the_new_default_fits()
    {
        await _harness.Main.OpenFileAsync(Take(Dcf));
        await _harness.Main.OpenFileAsync(Take(New, t =>
        {
            t = t.ReplaceLineEndings("\n").Replace("[2200", "[2100", StringComparison.Ordinal).Replace("=0x2200", "=0x2100", StringComparison.Ordinal)
                .Replace("DefaultValue=0x22000110", "DefaultValue=0x21000110", StringComparison.Ordinal)
                .Replace("Number of mapped objects\nObjectType=0x7\nDataType=0x0005\nAccessType=rw\nDefaultValue=2", "Number of mapped objects\nObjectType=0x7\nDataType=0x0005\nAccessType=rw\nDefaultValue=1", StringComparison.Ordinal);
            int start = t.IndexOf("[1A00sub2]", StringComparison.Ordinal), end = t.IndexOf("\n[", start, StringComparison.Ordinal);
            return t.Remove(start, (end < 0 ? t.Length : end + 1) - start);
        }));
        await EnterAsync();
        MigrationRowViewModel open = Migration.Rows.Single(r => r.Address.StartsWith("0x1A00", StringComparison.Ordinal) && r.Item.NeedsDecision);
        open.Item.Source.Should().Be(new ParameterAddress(0x1A00, 0));

        Migration.SelectedRows = [open];
        Migration.OtherText = "2";

        (Migration.CanKeep, Migration.CanTypeOther, Migration.TakeOtherCommand.CanExecute(null), Migration.TakeDefaultCommand.CanExecute(null)).Should().Be((false, false, false, true));
    }

    [Fact]
    public async Task The_entries_of_a_mapping_are_decided_together()
    {
        await _harness.Main.OpenFileAsync(Take(Dcf));
        await _harness.Main.OpenFileAsync(Take(New, t => t.Replace("DefaultValue=0x22000110", "DefaultValue=0x20060010", StringComparison.Ordinal)
            .Replace("Number of mapped objects\nObjectType=0x7\nDataType=0x0005\nAccessType=rw\nDefaultValue=2", "Number of mapped objects\nObjectType=0x7\nDataType=0x0005\nAccessType=rw\nDefaultValue=1", StringComparison.Ordinal)
            .Replace("[2200", "[2100", StringComparison.Ordinal).Replace("=0x2200", "=0x2100", StringComparison.Ordinal)));
        await EnterAsync();

        Select("0x1A00:01");
        (Migration.IsMapping, Migration.CanDecideOne, Migration.CanTypeOther, Migration.TakeOtherCommand.CanExecute(null)).Should().Be((true, true, false, false));
        Migration.TakeDefaultCommand.Execute(null);

        Migration.Rows.Where(r => r.Address.StartsWith("0x1A00", StringComparison.Ordinal)).Should().HaveCount(2).And.OnlyContain(r => r.IsDecided);
    }

    [Fact]
    public async Task Without_a_choice_the_document_in_front_and_the_only_DCF_are_taken()
    {
        await _harness.Main.OpenFileAsync(Take(Dcf));
        await _harness.Main.OpenFileAsync(Take(New));
        await EnterAsync();

        Migration.NewSheet.Selected!.Title.Should().Be(New);
        Migration.Configuration.Selected!.Title.Should().Be(Dcf);
        Migration.OldSheet.Selected.Should().BeNull();
        Migration.NoteText.Should().Be("Without the old EDS or XDD, the defaults in the configuration count as the old ones.");
        _harness.Main.CloseDocumentCommand.CanExecute(null).Should().BeTrue();
        await ChooseAsync(Migration.NewSheet, Harness.TestFile("sample-device.eds"));

        await _harness.Main.CloseDocumentCommand.ExecuteAsync(null);
        Migration.HasAnySide.Should().BeFalse();
        Migration.HasResult.Should().BeFalse();
        Migration.NewSheet.Sources.Should().ContainSingle("files that are not open go with the choice");
        _harness.Main.Documents.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_DCF_in_front_is_taken()
    {
        await _harness.Main.OpenFileAsync(Take(New));
        await _harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        await _harness.Main.OpenFileAsync(Take(Dcf));

        await EnterAsync();

        Migration.Configuration.Selected!.Title.Should().Be(Dcf);
        Migration.NewSheet.Selected.Should().BeNull("which version to go to is the user's choice");
    }

    [Fact]
    public void A_value_that_became_read_only_is_lost()
        => new MigrationRowViewModel(new MigrationItem(MigrationOutcome.ReadOnly, new(0x2000, 0), new(0x2000, 0), "P", "1", NewDefault: "2"), null, _harness.Localizer).IsLost.Should().BeTrue();

    [Fact]
    public async Task Of_several_DCFs_none_is_taken()
    {
        await _harness.Main.OpenFileAsync(Take(Dcf));
        await _harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        await _harness.Main.OpenFileAsync(Take(New));

        await EnterAsync();

        Migration.Configuration.Selected.Should().BeNull();
        Migration.Configuration.Sources.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_file_of_another_format_is_refused()
    {
        await EnterAsync();
        await ChooseAsync(Migration.Configuration, Take(New));
        Migration.Configuration.Selected.Should().BeNull();
        _harness.Main.StatusText.Should().Be("valve-2.0.eds was not taken: the format needed here is DCF/XDC.");

        await ChooseAsync(Migration.OldSheet, Path.Join(_files.Directory, "notes.txt"));
        _harness.Main.StatusText.Should().StartWith("notes.txt was not taken");

        _harness.FilePicker.OpenPath = null;
        await Migration.NewSheet.ChooseFileCommand.ExecuteAsync(null);
        Migration.HasAnySide.Should().BeFalse();
    }

    [Fact]
    public async Task The_lists_follow_the_documents()
    {
        await StartAsync();
        string dcf = Migration.Configuration.Selected!.Path;

        await _harness.Main.CloseDocumentCommand.ExecuteAsync(_harness.Main.ActiveDocument);
        Migration.Configuration.Selected!.Document.Should().BeNull();
        Migration.Configuration.Selected.Path.Should().Be(dcf);

        await _harness.Main.OpenFileAsync(dcf);
        Migration.Configuration.Selected!.Document.Should().BeSameAs(_harness.Main.ActiveDocument);
        Migration.Configuration.Sources.Should().ContainSingle();

        // A file that was chosen before and is opened now is still not the choice.
        string second = Take(Dcf, into: Path.Join(_files.Directory, "second"));
        await ChooseAsync(Migration.Configuration, second);
        await ChooseAsync(Migration.Configuration, dcf);
        await _harness.Main.OpenFileAsync(second);
        Migration.Configuration.Selected!.Path.Should().Be(dcf);
        Migration.Configuration.Sources.Should().HaveCount(2);

        // One that is not chosen changes nothing, and one that was never saved leaves nothing.
        string newer = Migration.NewSheet.Selected!.Path;
        await _harness.Main.OpenFileAsync(Take("sample-device.eds"));
        await _harness.Main.CloseDocumentCommand.ExecuteAsync(_harness.Main.ActiveDocument);
        Migration.NewSheet.Selected!.Path.Should().Be(newer);
        _harness.Main.NewCommand.Execute(null);
        _harness.Main.NewDevice.SelectedTemplate = _harness.Main.NewDevice.Templates[0];
        _harness.Main.NewDevice.VendorName = "Vendor";
        _harness.Main.NewDevice.CreateCommand.Execute(null);
        DocumentViewModel made = _harness.Main.ActiveDocument!;
        Migration.NewSheet.Selected = Migration.NewSheet.Sources.Single(s => ReferenceEquals(s.Document, made));
        await Migration.Running;
        Migration.HasResult.Should().BeTrue();
        Migration.ShowDecisions = Migration.ShowLost = true;
        await ApplyAsync("0x2005", f => f.Factor = "2");
        _harness.FilePicker.SuggestedRulesPath.Should().Be(Path.GetFileNameWithoutExtension(made.Title) + MigrationRuleFile.Extension);
        await _harness.Main.CloseDocumentCommand.ExecuteAsync(made);
        Migration.NewSheet.Selected.Should().BeNull();
    }

    [Fact]
    public async Task The_old_EDS_that_was_chosen_stays_and_one_that_was_found_follows_the_DCF()
    {
        await StartAsync();
        await ChooseAsync(Migration.Configuration, Take(Dcf, into: Path.Join(_files.Directory, "alone")));
        Migration.OldSheet.Selected.Should().BeNull();

        await ChooseAsync(Migration.OldSheet, Path.Join(_files.Directory, Old));
        await ChooseAsync(Migration.Configuration, Path.Join(_files.Directory, Dcf));
        Migration.OldSheet.Selected!.Title.Should().Be(Old);
    }

    [Fact]
    public async Task What_cannot_be_read_or_migrated_is_said()
    {
        await StartAsync();
        await ChooseAsync(Migration.NewSheet, Path.Join(_files.Directory, "gone.eds"));
        Migration.HasError.Should().BeTrue();
        Migration.ErrorText.Should().Contain("gone.eds");
        Migration.HasResult.Should().BeFalse();

        await ChooseAsync(Migration.NewSheet, Path.Join(_files.Directory, New));
        await ChooseAsync(Migration.Configuration, Take(Dcf, t => t.Replace("NodeID=5", "NodeID=0", StringComparison.Ordinal), Path.Join(_files.Directory, "none")));
        Migration.ErrorText.Should().Be("machine-4711.dcf cannot be migrated: it has no node-ID from 1 to 127.");
    }

    [Fact]
    public async Task Nothing_is_created_while_other_files_are_read()
    {
        await StartAsync();
        Migration.SelectedRows = [.. Migration.Rows.Where(r => r.Item.NeedsDecision)];
        Migration.TakeDefaultCommand.Execute(null);
        Migration.CreateCommand.CanExecute(null).Should().BeTrue();

        CompareSourceViewModel sheet = Migration.NewSheet.Selected!;
        var reading = new TaskCompletionSource();
        _documents.BeforeRead = _ => reading.Task;
        Migration.NewSheet.Selected = Migration.NewSheet.For(Path.Join(_files.Directory, "gone.eds"));
        (Migration.HasResult, Migration.CreateCommand.CanExecute(null)).Should().Be((true, false));
        reading.SetResult();
        await Migration.Running;
        Migration.CreateCommand.CanExecute(null).Should().BeFalse();

        Migration.NewSheet.Selected = sheet;
        await Migration.Running;
        Migration.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task Only_the_last_of_several_runs_shows()
    {
        await StartAsync();
        CompareSourceViewModel first = Migration.NewSheet.Selected!, gone = Migration.NewSheet.For(Path.Join(_files.Directory, "gone.eds"));

        Migration.NewSheet.Selected = gone;
        Task failing = Migration.Running;
        Migration.NewSheet.Selected = first;
        Task dropped = Migration.Running;
        Migration.NewSheet.Selected = null;
        Migration.NewSheet.Selected = first;
        await Task.WhenAll(failing, dropped, Migration.Running);

        Migration.HasResult.Should().BeTrue();
        Migration.HasError.Should().BeFalse();
    }

    [Fact]
    public async Task The_report_holds_the_decisions()
    {
        string path = Path.Join(_files.Directory, "report.md");
        var harness = new Harness(reportTo: path);
        Take(Old);
        await harness.Main.OpenFileAsync(Take(Dcf));
        await harness.Main.OpenFileAsync(Take(New));
        harness.Main.SwitchViewCommand.Execute(ShellView.Migration);
        await harness.Main.Migration.Running;

        await harness.Main.ExportMigrationReportCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().Be("machine-4711-migration");
        harness.FilePicker.OfferedReportFormats.Should().Equal(MigrationReportFormats.All);
        File.ReadAllText(path).Should().Contain("DCF migration: machine-4711.dcf to valve-2.0.eds");
        var cancelled = new Harness();
        await cancelled.Main.OpenFileAsync(Take(Dcf));
        await cancelled.Main.OpenFileAsync(Take(New));
        cancelled.Main.SwitchViewCommand.Execute(ShellView.Migration);
        await cancelled.Main.Migration.Running;
        string status = cancelled.Main.StatusText;
        await cancelled.Main.ExportMigrationReportCommand.ExecuteAsync(null);
        cancelled.Main.StatusText.Should().Be(status);
    }

    [Fact]
    public async Task Only_a_DCF_in_front_can_be_migrated()
    {
        _harness.Main.MigrateDcfCommand.CanExecute(null).Should().BeFalse();
        await _harness.Main.OpenFileAsync(Take(New));
        _harness.Main.MigrateDcfCommand.CanExecute(null).Should().BeFalse();
        _harness.Main.MigrateDcfCommand.Execute(null);
        _harness.Main.IsShowingMigration.Should().BeFalse();

        // Text that is refused has to be put right first.
        await _harness.Main.OpenFileAsync(Take(Dcf));
        DocumentViewModel document = _harness.Main.ActiveDocument!;
        document.GoTo(0x2001, null);
        document.SelectedEntry!.ValueField.BeginEdit();
        document.SelectedEntry.ValueField.EditText = "abc";
        _harness.Main.MigrateDcfCommand.Execute(null);
        _harness.Main.IsShowingMigration.Should().BeFalse();
        document.SelectedEntry.ValueField.EditText = "120";
        _harness.Main.MigrateDcfCommand.Execute(null);
        _harness.Main.IsShowingMigration.Should().BeTrue();
        Migration.Configuration.Selected!.Document.Should().BeSameAs(document);
        document.Document.ObjectDictionary.Objects[0x2001].ParameterValue.Should().Be("120");
    }

    [Theory]
    [InlineData(ValueInputProblem.NotAnInteger, null, "Edit_Error_NotInteger")]
    [InlineData(ValueInputProblem.NotAReal, null, "Edit_Error_NotReal")]
    [InlineData(ValueInputProblem.NotSingleLine, null, "Edit_Error_SingleLine")]
    [InlineData(ValueInputProblem.ControlCharacter, null, "Edit_Error_ControlCharacter")]
    [InlineData(ValueInputProblem.OutOfRange, "0 … 255", "Edit_Error_OutOfRange")]
    [InlineData(ValueInputProblem.OutOfRange, null, "Edit_Error_OutOfRange")]
    public void Every_refusal_has_its_text(ValueInputProblem problem, string? range, string key)
        => ObjectFieldViewModel.Refusal(new ValueInputResult(problem, null, range))(_harness.Localizer).Should().Be(_harness.Localizer.Format(key, range ?? string.Empty));

    [Fact]
    public async Task The_palette_has_the_commands()
    {
        await _harness.Main.OpenFileAsync(Take(New));
        await _harness.Main.OpenFileAsync(Take(Dcf));
        Run("Migrate configuration to another version…");
        _harness.Main.IsShowingMigration.Should().BeTrue();
        await ChooseAsync(Migration.NewSheet, Path.Join(_files.Directory, New));

        Run("Export migration report…");
        _harness.FilePicker.SuggestedReportName.Should().Be("machine-4711-migration");

        _harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        _harness.Main.OpenPaletteCommand.Execute(null);
        _harness.Main.Palette.Query = "Export migration report…";
        _harness.Main.Palette.Results.Single().Detail.Should().Be("Only while its view is in front");
        _harness.Main.Palette.Close();
        Run("Go to the migration view");
        _harness.Main.IsShowingMigration.Should().BeTrue();

        void Run(string title)
        {
            _harness.Main.OpenPaletteCommand.Execute(null);
            _harness.Main.Palette.Query = title;
            _harness.Main.Palette.RunSelected();
        }
    }

    [Theory]
    [InlineData("1,5", true)]
    [InlineData("-0.0000000000000000000000000001", true)]
    [InlineData("0.00000000000000000000000000015", false)] // would be read as 2e-28
    [InlineData("1x", false)]
    public void A_number_that_would_be_rounded_is_none_for_a_rule(string text, bool expected)
        => MigrationRuleFormViewModel.TryNumber(text, out _).Should().Be(expected);

    // A new file whose signature is not the one of its parameters, and a confirmation that is about the old ones.
    [Fact]
    public async Task A_signature_that_cannot_be_calculated_and_a_dropped_confirmation_are_told()
    {
        Take("safety-encoder.eds");
        await _harness.Main.OpenFileAsync(Take("safety-encoder.dcf", t => t.Replace("[13FE]", "[13FE]\nParameterValue=0xA5", StringComparison.Ordinal)));
        _harness.Main.MigrateDcfCommand.Execute(null);
        await ChooseAsync(Migration.NewSheet, Take("safety-encoder.eds", WithoutCycleTime, Path.Join(_files.Directory, "new")));

        Row("0x13FE").OutcomeText.Should().Be("Confirmation not taken over");
        Migration.ShowLost = false;
        Migration.Rows.Should().NotContain(r => r.Address == "0x13FE:00");

        Migration.SelectedRows = [.. Migration.Rows];
        Migration.TakeDefaultCommand.Execute(null);
        await Migration.Running;
        Migration.SummaryText.Should().Be("Everything is decided. The new file can be created. These signatures cannot be calculated: 0x13FF:01 (0x1301:02).");
        Migration.CreateCommand.CanExecute(null).Should().BeTrue();
    }

    internal static string WithoutCycleTime(string text)
    {
        int at = text.IndexOf("DefaultValue=", text.IndexOf("[1301sub2]", StringComparison.OrdinalIgnoreCase), StringComparison.Ordinal);
        return text.Remove(at, text.IndexOf('\n', at) + 1 - at);
    }
}
