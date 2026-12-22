using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>
/// What a move says about the PDO mapping entries that followed it, and how they show the new
/// address. A new CiA 401 device maps 0x6000:01 in the first TPDO.
/// </summary>
public sealed class MoveReferencesTests
{
    private const string Before = "0x6000:01 · Digital inputs: Inputs · 8 bit";
    private const string After = "0x6100:01 · Digital inputs: Inputs · 8 bit";

    private static Harness NewIoDevice()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.SelectedTemplate = harness.Main.NewDevice.Templates.Single(t => t.Template.Id == "cia401");
        harness.Main.NewDevice.ProductName = "I/O";
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        return harness;
    }

    private static ObjectEntryViewModel Select(Harness harness, ushort index, byte? subIndex = null)
    {
        harness.Document.GoTo(index, subIndex).Should().BeTrue();
        return harness.Document.SelectedEntry!;
    }

    private static void Move(Harness harness, ushort index, byte? subIndex, string to)
    {
        Select(harness, index, subIndex).MoveCommand.Execute(null);
        harness.Document.StructureForm!.IndexText = to;
        harness.Document.StructureForm.SubmitCommand.Execute(null);
        harness.Document.StructureForm.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_move_shows_the_mapping_at_the_new_address_and_counts_it(bool table)
    {
        Harness harness = NewIoDevice();
        harness.Document.IsTableView = table;
        ObjectEntryViewModel mapping = Select(harness, 0x1A00, 1);
        mapping.DefaultMappingText.Should().Be(Before);
        var raised = new List<string?>();
        mapping.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        Move(harness, 0x6000, null, "6100");

        harness.Main.StatusText.Should().Be("0x6000 moved to 0x6100. References that followed: 1.");
        raised.Should().Contain(string.Empty, "what is bound to the entry is read again");
        mapping.DefaultValue.Should().Be("0x61000108");
        mapping.DefaultMappingText.Should().Be(After);
        Select(harness, 0x1A00, 1).Should().BeSameAs(mapping);
        if (table)
        {
            harness.Document.Rows.Should().Contain(mapping);
        }

        // One step takes back the move and the mapping.
        harness.Document.Undo();

        harness.Document.History.CanUndo.Should().BeFalse();
        harness.Main.StatusText.Should().Be("0x6100 moved to 0x6000. References that followed: 1.");
        mapping.DefaultValue.Should().Be("0x60000108");
        mapping.DefaultMappingText.Should().Be(Before);

        harness.Document.Redo();

        harness.Main.StatusText.Should().Be("0x6000 moved to 0x6100. References that followed: 1.");
        mapping.DefaultMappingText.Should().Be(After);
    }

    [Fact]
    public void A_moved_sub_object_takes_its_mapping_along()
    {
        Harness harness = NewIoDevice();
        ObjectEntryViewModel mapping = Select(harness, 0x1A00, 1);

        Move(harness, 0x6000, 1, "5");

        harness.Main.StatusText.Should().Be("0x6000:01 moved to 0x6000:05. References that followed: 1.");
        mapping.DefaultMappingText.Should().Be("0x6000:05 · Digital inputs: Inputs · 8 bit");

        harness.Document.Undo();

        mapping.DefaultMappingText.Should().Be(Before);
    }

    [Fact]
    public void A_move_that_nothing_names_says_where_to_only_in_the_language_shown()
    {
        Harness harness = NewIoDevice();

        Move(harness, 0x6002, null, "6102");

        harness.Main.StatusText.Should().Be("0x6002 moved to 0x6102.");

        harness.Localizer.SetLanguage("de");

        harness.Main.StatusText.Should().Be("0x6002 nach 0x6102 verschoben.");
    }
}
