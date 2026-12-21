using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The undo and redo stacks and the "modified" flag, without a document.</summary>
public sealed class EditHistoryTests
{
    private int _value;

    // Sets _value to the given number; takes back to what it was.
    private EditCommand Set(int to)
    {
        int from = 0;
        return new EditCommand(
            _ => $"set {to}",
            () =>
            {
                from = _value;
                _value = to;
            },
            () => _value = from);
    }

    [Fact]
    public void A_history_without_changes_is_not_modified_and_cannot_undo_or_redo()
    {
        var history = new EditHistory();

        history.IsModified.Should().BeFalse();
        history.CanUndo.Should().BeFalse();
        history.CanRedo.Should().BeFalse();
        history.Undo().Should().BeFalse();
        history.Redo().Should().BeFalse();
        history.UndoDescription.Should().BeNull();
    }

    [Fact]
    public void Execute_applies_the_command_and_marks_the_history_modified()
    {
        var history = new EditHistory();

        history.Execute(Set(5));

        _value.Should().Be(5);
        history.IsModified.Should().BeTrue();
        history.CanUndo.Should().BeTrue();
        history.CanRedo.Should().BeFalse();
        history.Position.Should().Be(1);
    }

    [Fact]
    public void Undo_and_redo_walk_back_and_forth_without_limit()
    {
        var history = new EditHistory();
        for (int i = 1; i <= 500; i++)
        {
            history.Execute(Set(i));
        }

        _value.Should().Be(500);
        while (history.Undo())
        {
            // Every step back or forth is taken until there is none left.
        }

        _value.Should().Be(0);
        history.Position.Should().Be(0);
        history.CanRedo.Should().BeTrue();

        while (history.Redo())
        {
            // Every step back or forth is taken until there is none left.
        }

        _value.Should().Be(500);
        history.Position.Should().Be(500);
    }

    [Fact]
    public void Undoing_back_to_the_start_is_not_a_modification()
    {
        var history = new EditHistory();
        history.Execute(Set(1));
        history.Execute(Set(2));

        history.Undo();
        history.IsModified.Should().BeTrue();
        history.Undo();

        history.IsModified.Should().BeFalse();
        history.Redo();
        history.IsModified.Should().BeTrue();
    }

    [Fact]
    public void Saving_marks_the_current_position_clean_and_undoing_past_it_modifies_again()
    {
        var history = new EditHistory();
        history.Execute(Set(1));
        history.Execute(Set(2));
        history.MarkClean();

        history.IsModified.Should().BeFalse();
        history.Undo();
        history.IsModified.Should().BeTrue();
        history.Redo();
        history.IsModified.Should().BeFalse("the saved state is back");
        history.Execute(Set(3));
        history.IsModified.Should().BeTrue();
    }

    [Fact]
    public void A_new_change_after_undoing_past_the_saved_state_cannot_return_to_it()
    {
        var history = new EditHistory();
        history.Execute(Set(1));
        history.Execute(Set(2));
        history.MarkClean();
        history.Undo();

        // Position 2 again, but not the state that was saved.
        history.Execute(Set(9));

        history.Position.Should().Be(2);
        history.IsModified.Should().BeTrue();
        history.Undo();
        history.Undo();
        history.IsModified.Should().BeTrue("the saved state is gone for good");
    }

    [Fact]
    public void A_new_change_drops_what_could_be_redone_but_keeps_a_saved_state_before_it()
    {
        var history = new EditHistory();
        history.Execute(Set(1));
        history.MarkClean();
        history.Execute(Set(2));
        history.Undo();
        history.CanRedo.Should().BeTrue();

        history.Execute(Set(3));

        history.CanRedo.Should().BeFalse();
        history.IsModified.Should().BeTrue();
        history.Undo();
        history.IsModified.Should().BeFalse("position 1 is still the saved state");
    }

    [Fact]
    public void A_snapshot_taken_before_saving_keeps_edits_made_while_the_file_was_written_modified()
    {
        var history = new EditHistory();
        history.Execute(Set(1));
        EditPoint point = history.Snapshot();

        history.Execute(Set(2));
        history.MarkClean(point);

        history.IsModified.Should().BeTrue("the second change is not in the saved file");
        history.Undo();
        history.IsModified.Should().BeFalse();
    }

    [Fact]
    public void A_snapshot_that_no_longer_exists_leaves_the_history_modified()
    {
        var history = new EditHistory();
        history.Execute(Set(1));
        history.Execute(Set(2));
        EditPoint point = history.Snapshot();

        // While the file is written: undo, and a different change.
        history.Undo();
        history.Execute(Set(7));
        history.MarkClean(point);

        history.IsModified.Should().BeTrue();
        history.Undo();
        history.Undo();
        history.IsModified.Should().BeTrue();
    }

    [Fact]
    public void A_snapshot_that_was_undone_meanwhile_can_still_be_the_saved_state()
    {
        var history = new EditHistory();
        history.Execute(Set(1));
        history.Execute(Set(2));
        EditPoint point = history.Snapshot();

        history.Undo();
        history.MarkClean(point);

        history.IsModified.Should().BeTrue();
        history.Redo();
        history.IsModified.Should().BeFalse();
    }

    [Fact]
    public void Events_report_every_change_and_say_what_happened()
    {
        var history = new EditHistory();
        var kinds = new List<EditKind>();
        int changes = 0;
        history.Applied += (_, e) => kinds.Add(e.Kind);
        history.Changed += (_, _) => changes++;

        history.Execute(Set(1));
        history.Undo();
        history.Redo();
        history.MarkClean();

        kinds.Should().Equal(EditKind.Do, EditKind.Undo, EditKind.Redo);
        changes.Should().Be(4);
    }

    [Fact]
    public void The_descriptions_are_those_of_the_commands_to_undo_and_redo()
    {
        var history = new EditHistory();
        history.Execute(Set(1));
        history.Execute(Set(2));
        history.Undo();

        history.UndoDescription!(null!).Should().Be("set 1");
        history.RedoDescription!(null!).Should().Be("set 2");
    }
}
