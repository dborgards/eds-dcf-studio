using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class ObjectRowFormatTests
{
    [Fact]
    public void A_csv_row_separates_the_fields_with_commas_and_has_no_line_break()
        => ObjectRowFormat.Csv(["0x1018", "0x01", "Vendor ID", "", null]).Should().Be("0x1018,0x01,Vendor ID,,");

    [Theory]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("two\nlines", "\"two\nlines\"")]
    [InlineData("two\r\nlines", "\"two\r\nlines\"")]
    [InlineData("plain", "plain")]
    public void A_csv_field_is_quoted_as_rfc_4180_requires(string field, string expected)
        => ObjectRowFormat.Csv([field]).Should().Be(expected);

    [Fact]
    public void A_markdown_row_is_enclosed_in_pipes()
        => ObjectRowFormat.Markdown(["0x1018", "", "Identity"]).Should().Be("| 0x1018 |  | Identity |");

    [Fact]
    public void A_pipe_in_a_markdown_cell_is_escaped_and_line_breaks_become_spaces()
        => ObjectRowFormat.Markdown(["a|b", "x\ny"]).Should().Be("| a\\|b | x y |");
}
