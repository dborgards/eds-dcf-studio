using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The line below the value of a PDO mapping entry that names the mapped object.</summary>
public sealed class PdoMappingNamesTests
{
    private static (Harness Harness, DocumentViewModel Document) Drive()
    {
        var harness = new Harness();
        var service = new DeviceDocumentService();
        DeviceDocument device = service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia402"), new NewDeviceOptions("Vendor", "Product"));
        var document = new DocumentViewModel(device, service, harness.Localizer, harness.Clipboard);
        harness.Main.Documents.Add(document);
        return (harness, document);
    }

    private static ObjectEntryViewModel Select(DocumentViewModel document, ushort index, byte? subIndex = null)
    {
        document.GoTo(index, subIndex).Should().BeTrue();
        return document.SelectedEntry!;
    }

    private static void Type(ObjectFieldViewModel field, string text)
    {
        field.BeginEdit();
        field.EditText = text;
        field.Commit().Should().BeTrue();
    }

    [Fact]
    public void A_mapping_entry_names_the_object_it_maps()
    {
        (_, DocumentViewModel document) = Drive();

        ObjectEntryViewModel entry = Select(document, 0x1A00, 0x01);

        entry.DefaultValue.Should().Be("0x60410010");
        entry.HasDefaultMapping.Should().BeTrue();
        entry.DefaultMappingText.Should().Be("0x6041:00 · Statusword · 16 bit");
        entry.HasValueMapping.Should().BeFalse("an EDS has no configured value");
    }

    [Fact]
    public void Only_the_entries_of_a_mapping_parameter_have_the_line()
    {
        (_, DocumentViewModel document) = Drive();

        Select(document, 0x1A00, 0x00).HasDefaultMapping.Should().BeFalse("sub-index 0 counts the entries");
        Select(document, 0x1A00).HasDefaultMapping.Should().BeFalse();
        Select(document, 0x1800, 0x01).HasDefaultMapping.Should().BeFalse("a COB-ID is no mapping");
        Select(document, 0x6041).HasDefaultMapping.Should().BeFalse();
    }

    [Fact]
    public void The_line_follows_the_value_a_gap_and_an_object_that_is_missing()
    {
        (_, DocumentViewModel document) = Drive();
        ObjectEntryViewModel entry = Select(document, 0x1A00, 0x01);

        Type(entry.DefaultValueField, "0x00050008");
        entry.DefaultMappingText.Should().Be("0x0005:00 · UNSIGNED8 · 8 bit", "a data type fills a gap");

        Type(entry.DefaultValueField, "0x5FFF0120");
        entry.DefaultMappingText.Should().Be("0x5FFF:01 · not in the object dictionary · 32 bit");

        Type(entry.DefaultValueField, "0x60410110");
        entry.DefaultMappingText.Should().Be("0x6041:01 · not in the object dictionary · 16 bit", "the object has no sub-object");

        Type(entry.DefaultValueField, "0");
        entry.HasDefaultMapping.Should().BeFalse("0 is an unused entry");

        document.Undo();
        document.Undo();
        document.Undo();
        document.Undo();
        entry.DefaultMappingText.Should().Be("0x6041:00 · Statusword · 16 bit");
    }

    [Fact]
    public void The_line_follows_the_name_of_the_mapped_object_and_the_language()
    {
        (Harness harness, DocumentViewModel document) = Drive();
        ObjectEntryViewModel status = Select(document, 0x6041);
        Type(status.NameField, "Zustand");

        ObjectEntryViewModel entry = Select(document, 0x1A00, 0x01);
        entry.DefaultMappingText.Should().Be("0x6041:00 · Zustand · 16 bit");

        var raised = new List<string?>();
        entry.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        document.Undo();
        document.GoTo(0x1A00, 0x01);

        entry.DefaultMappingText.Should().Be("0x6041:00 · Statusword · 16 bit");

        harness.Localizer.SetLanguage("de");

        entry.DefaultMappingText.Should().Be("0x6041:00 · Statusword · 16 Bit");
        raised.Should().Contain(nameof(ObjectEntryViewModel.DefaultMappingText));
    }
}
