using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class CompareTakeOverTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private string Copy(string name, string newName, Func<string, string>? change = null)
    {
        string path = Path.Join(_files.Directory, newName);
        string text = File.ReadAllText(Harness.TestFile(name));
        File.WriteAllText(path, change?.Invoke(text) ?? text);
        return path;
    }

    private static string WithHeartbeat(string text)
    {
        int value = text.IndexOf("DefaultValue=", text.IndexOf("[1017]", StringComparison.Ordinal), StringComparison.Ordinal);
        return text[..value] + "DefaultValue=777" + text[text.IndexOfAny(['\r', '\n'], value)..];
    }

    // The sample on the left, a revision with another heartbeat time on the right, both open.
    private async Task<(Harness Harness, CompareViewModel Compare)> OpenAsync()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "old.eds"));
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "new.eds", WithHeartbeat));
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        await harness.Main.Compare.Running;
        return (harness, harness.Main.Compare);
    }

    private static string? Heartbeat(DocumentViewModel document) => document.Document.ObjectDictionary.Objects[0x1017].DefaultValue;

    [Fact]
    public async Task A_value_is_taken_over_as_a_change_of_the_other_document_and_taken_back_from_here()
    {
        (Harness harness, CompareViewModel compare) = await OpenAsync();
        ComparisonRowViewModel row = compare.Rows.Single();
        row.CanTakeToLeft.Should().BeTrue();
        row.CanTakeToRight.Should().BeTrue();
        string? before = Heartbeat(compare.Left!.Document!);
        harness.Main.UndoCommand.CanExecute(null).Should().BeFalse();

        await compare.TakeToLeftCommand.ExecuteAsync(row);

        Heartbeat(compare.Left.Document!).Should().Be("777");
        compare.ShowSame.Should().BeTrue();
        compare.Left.IsModified.Should().BeTrue();
        compare.Right!.IsModified.Should().BeFalse();
        harness.Main.IsShowingCompare.Should().BeTrue();
        harness.Main.StatusText.Should().Be("0x1017 taken over into old.eds, not saved yet.");
        harness.Main.UndoText.Should().Be("Undo: Take 0x1017 over from new.eds");

        harness.Main.UndoCommand.Execute(null);
        await compare.Running;

        Heartbeat(compare.Left.Document!).Should().Be(before);
        compare.Rows.Should().ContainSingle();
        compare.Left.IsModified.Should().BeFalse();
        harness.Main.StatusText.Should().Be("0x1017 in old.eds is as it was before.");
        harness.Main.UndoCommand.CanExecute(null).Should().BeFalse();

        harness.Main.RedoCommand.Execute(null);
        await compare.Running;

        Heartbeat(compare.Left.Document!).Should().Be("777");
        compare.ShowSame.Should().BeTrue();
    }

    [Fact]
    public async Task A_change_made_in_the_document_meanwhile_is_not_taken_back_from_here()
    {
        (Harness harness, CompareViewModel compare) = await OpenAsync();
        await compare.TakeToLeftCommand.ExecuteAsync(compare.Rows.Single());
        DocumentViewModel document = compare.Left!.Document!;
        document.GoTo(0x1000, null);
        document.Run(StructureAction.Duplicate);
        document.CloseStructureForm();
        ObjectFieldViewModel name = document.SelectedEntry!.NameField;
        name.BeginEdit();
        name.EditText = "Another name";
        name.Commit();

        harness.Main.UndoCommand.CanExecute(null).Should().BeFalse();
        harness.Main.UndoText.Should().Be("Undo");
        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        document.CanUndo.Should().BeTrue();
    }

    [Fact]
    public async Task A_value_that_was_typed_and_is_refused_stops_it_and_what_was_stored_before_shows()
    {
        (Harness harness, CompareViewModel compare) = await OpenAsync();
        DocumentViewModel document = compare.Left!.Document!;
        document.GoTo(0x1000, null);
        ObjectFieldViewModel name = document.SelectedEntry!.NameField;
        name.BeginEdit();
        name.EditText = "Another name";
        ObjectFieldViewModel value = document.SelectedEntry.DefaultValueField;
        value.BeginEdit();
        value.EditText = "no number";

        await compare.TakeToLeftCommand.ExecuteAsync(compare.Rows.Single());

        harness.Main.StatusText.Should().Contain("old.eds");
        Heartbeat(document).Should().NotBe("777");
        compare.Rows.Select(r => r.Address).Should().Equal("0x1000", "0x1017");
    }

    [Fact]
    public async Task Only_what_the_filter_shows_is_taken_over()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "old.eds"));
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "new.eds", t => WithHeartbeat(t).Replace("ParameterName=Producer Heartbeat Time", "ParameterName=Heartbeat", StringComparison.Ordinal)));
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        CompareViewModel compare = harness.Main.Compare;
        await compare.Running;
        compare.ShowDescriptions = false;

        await compare.TakeToLeftCommand.ExecuteAsync(compare.Rows.Single());

        compare.ShowNoMatches.Should().BeTrue();
        compare.ShowDescriptions = true;
        compare.Rows.Single().Attributes.Should().ContainSingle(a => a.Name == "ParameterName");
    }

    [Fact]
    public async Task A_file_that_is_not_open_is_opened_and_not_written()
    {
        string old = Copy("sample-device.eds", "old.eds");
        string text = File.ReadAllText(old);
        var harness = new Harness(pickedFile: old);
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "new.eds", WithHeartbeat));
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        CompareViewModel compare = harness.Main.Compare;
        await compare.ChooseLeftFileCommand.ExecuteAsync(null);

        await compare.TakeToLeftCommand.ExecuteAsync(compare.Rows.Single());

        harness.Main.IsShowingCompare.Should().BeTrue();
        harness.Main.Documents.Select(d => d.Title).Should().Equal("new.eds", "old.eds");
        compare.Left!.Document.Should().BeSameAs(harness.Main.Documents[1]);
        compare.Left.IsModified.Should().BeTrue();
        compare.ShowSame.Should().BeTrue();
        File.ReadAllText(old).Should().Be(text);
    }

    [Fact]
    public async Task An_opened_XDD_takes_over_objects_like_any_document()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("convert-device.xdd"));
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "new.eds"));
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        CompareViewModel compare = harness.Main.Compare;
        await compare.Running;

        compare.Rows.Where(r => r.IsObject).Should().NotBeEmpty().And.OnlyContain(r => r.CanTakeToRight && r.CanTakeToLeft);
        compare.Rows.Where(r => !r.IsObject).Should().OnlyContain(r => !r.CanTakeToLeft, "sections are taken over into EDS and DCF only");
        compare.CanTakeSeveralToLeft.Should().BeTrue();
        compare.CanTakeSeveralToRight.Should().BeTrue();
    }

    [Fact]
    public async Task The_next_row_is_chosen_so_that_the_keyboard_can_go_on()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("convert-device.eds"));
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "new.eds"));
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        CompareViewModel compare = harness.Main.Compare;
        await compare.Running;
        int count = compare.Rows.Count;
        int at = compare.Rows.ToList().FindIndex(r => r.IsObject && !r.IsChanged);
        ComparisonRowViewModel following = compare.Rows[at + 1];
        compare.SelectedRow = compare.Rows[at];

        await compare.TakeToRightCommand.ExecuteAsync(null);

        compare.Rows.Should().HaveCount(count - 1);
        compare.SelectedRow!.Address.Should().Be(following.Address);
    }

    private static string Newer(string text)
        => WithHeartbeat(text).Replace("ProductName=", "ProductName=New ", StringComparison.Ordinal);

    [Fact]
    public async Task A_section_is_taken_over_and_its_card_shows_it()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "old.eds"));
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "new.eds", t => Newer(t).Replace("CreationDate=12-20-2026", "CreationDate=02-03-2020", StringComparison.Ordinal)));
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        CompareViewModel compare = harness.Main.Compare;
        await compare.Running;
        DocumentViewModel old = compare.Left!.Document!;
        string before = old.Document.DeviceInfo.ProductName;

        await compare.TakeToLeftCommand.ExecuteAsync(compare.Rows.Single(r => r.Name == "[DeviceInfo]"));

        old.Document.DeviceInfo.ProductName.Should().Be("New " + before);
        old.ProductNameField.Text.Should().Be("New " + before);
        harness.Main.StatusText.Should().Be("[DeviceInfo] taken over into old.eds, not saved yet.");
        harness.Main.UndoCommand.Execute(null);
        await compare.Running;
        old.ProductNameField.Text.Should().Be(before);

        await compare.TakeToLeftCommand.ExecuteAsync(compare.Rows.Single(r => r.Name == "[FileInfo]"));

        Created(old).Should().Contain("2/3/2020");
        harness.Main.UndoCommand.Execute(null);
        Created(old).Should().Contain("12/20/2026");

        static string Created(DocumentViewModel document)
            => string.Join(' ', document.Sections.Single(s => s.Id == "File").Rows.Select(r => r.Value));
    }

    [Fact]
    public async Task All_that_shows_is_taken_over_in_one_step()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "old.eds"));
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "new.eds", Newer));
        DocumentViewModel changed = harness.Main.ActiveDocument!;
        changed.GoTo(0x2000, null);
        changed.Run(StructureAction.Remove);
        changed.GoTo(0x1018, 1);
        changed.Run(StructureAction.Remove);
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        CompareViewModel compare = harness.Main.Compare;
        await compare.Running;
        DocumentViewModel old = compare.Left!.Document!;
        int count = compare.Rows.Count;
        int objects = old.ObjectCount;
        compare.TakeSeveralText.Should().Be($"All shown: {count}");

        await compare.TakeSeveralToLeftCommand.ExecuteAsync(null);

        compare.ShowSame.Should().BeTrue();
        compare.CanTakeSeveral.Should().BeFalse();
        old.ObjectCount.Should().Be(objects - 1);
        old.GoTo(0x1018, 1).Should().BeFalse();
        harness.Main.StatusText.Should().Be($"Differences taken over into old.eds: {count}. Not saved yet.");
        harness.Main.UndoText.Should().Be($"Undo: Take {count} differences over from new.eds");

        harness.Main.UndoCommand.Execute(null);
        await compare.Running;

        compare.Rows.Should().HaveCount(count);
        compare.Left.IsModified.Should().BeFalse();
        old.ObjectCount.Should().Be(objects);
        old.GoTo(0x1018, 1).Should().BeTrue();
        harness.Main.StatusText.Should().Be($"Differences taken back in old.eds: {count}.");
    }

    [Fact]
    public async Task With_several_rows_chosen_only_these_are_taken_over()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("convert-device.eds"));
        await harness.Main.OpenFileAsync(Copy("sample-device.eds", "new.eds"));
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        CompareViewModel compare = harness.Main.Compare;
        await compare.Running;
        int count = compare.Rows.Count;
        ComparisonRowViewModel[] chosen = [.. compare.Rows.Where(r => r.IsRemoved && r.IsObject && r.Entry.SubIndex is null).Take(2)];
        compare.SelectedRows = chosen;
        compare.TakeSeveralText.Should().Be("Selected: 2");

        await compare.TakeSeveralToRightCommand.ExecuteAsync(null);

        compare.Rows.Should().HaveCount(count - 2);
        compare.Rows.Select(r => r.Address).Should().NotContain(chosen.Select(r => r.Address));
        compare.SelectedRows.Should().BeEmpty();
    }

    [Fact]
    public async Task Closing_the_changed_document_forgets_what_was_taken_over()
    {
        (Harness harness, CompareViewModel compare) = await OpenAsync();
        await compare.TakeToLeftCommand.ExecuteAsync(compare.Rows.Single());
        compare.CanUndo.Should().BeTrue();

        await harness.Main.CloseDocumentCommand.ExecuteAsync(compare.Left!.Document);

        compare.CanUndo.Should().BeFalse();
        harness.Main.UndoCommand.CanExecute(null).Should().BeFalse();
    }
}
