using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class CopyAsTests
{
    private static async Task<(Harness Harness, ObjectEntryViewModel Entry)> OpenAsync(string address)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        ObjectEntryViewModel entry = harness.Document.Rows
            .Single(r => (r.IsSubObject ? $"{r.IndexText}:{r.SubIndexText}" : r.IndexText) == address);
        return (harness, entry);
    }

    [Fact]
    public async Task The_index_is_copied_as_hexadecimal_text()
    {
        (Harness harness, ObjectEntryViewModel entry) = await OpenAsync("0x1018:0x01");

        await entry.CopyIndexCommand.ExecuteAsync(null);

        harness.Clipboard.Copied.Should().Equal("0x1018");
    }

    [Fact]
    public async Task Index_and_sub_index_are_copied_as_written_in_the_tree()
    {
        (Harness harness, ObjectEntryViewModel sub) = await OpenAsync("0x1018:0x01");
        await sub.CopyAddressCommand.ExecuteAsync(null);
        harness.Clipboard.Last.Should().Be("0x1018:0x01");

        ObjectEntryViewModel obj = harness.Document.Rows.Single(r => r.IndexText == "0x1018" && !r.IsSubObject);
        await obj.CopyAddressCommand.ExecuteAsync(null);
        harness.Clipboard.Last.Should().Be("0x1018", "an object has no sub-index");
    }

    [Fact]
    public async Task A_csv_row_has_the_columns_of_the_table()
    {
        (Harness harness, ObjectEntryViewModel entry) = await OpenAsync("0x1017");

        await entry.CopyCsvRowCommand.ExecuteAsync(null);

        harness.Clipboard.Last.Should().Be("0x1017,,Producer Heartbeat Time,VAR,UNSIGNED16,rw,0,0,500");
    }

    [Fact]
    public async Task A_markdown_row_has_the_columns_of_the_table()
    {
        (Harness harness, ObjectEntryViewModel entry) = await OpenAsync("0x1018:0x02");

        await entry.CopyMarkdownRowCommand.ExecuteAsync(null);

        harness.Clipboard.Last.Should().Be("| 0x1018 | 0x02 | Product Code | VAR | UNSIGNED32 | ro | 0 | 0x00000002 |  |");
    }

    [Fact]
    public async Task The_row_has_one_field_for_each_column_of_the_table()
    {
        (_, ObjectEntryViewModel entry) = await OpenAsync("0x1000");

        entry.RowFields.Should().HaveCount(Enum.GetValues<ObjectTableColumn>().Length);
    }
}
