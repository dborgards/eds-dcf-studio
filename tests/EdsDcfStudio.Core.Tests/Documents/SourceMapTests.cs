using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

public sealed class SourceMapTests
{
    private const string Sample = """
        ; a comment before the first section

        [FileInfo]
        FileName=x.eds

        [1000]
        ParameterName=Device Type
        ; comment inside

        [1018]
        ParameterName=Identity
        SubNumber=2
        [1018sub0]
        ParameterName=Number of Entries

        ; a comment between sections
        [1018Sub1]
        ParameterName=Vendor ID
        """;

    [Fact]
    public void Sections_get_their_name_header_line_and_last_line()
    {
        var map = SourceMap.Parse(Sample);

        map.Sections.Select(s => (s.Name, s.FirstLine, s.LastLine)).Should().Equal(
            ("FileInfo", 3, 4),
            ("1000", 6, 7),
            ("1018", 10, 12),
            ("1018sub0", 13, 14),
            ("1018Sub1", 17, 18));
        map.LineCount.Should().Be(18);
    }

    [Fact]
    public void Blank_lines_and_comments_after_the_last_entry_do_not_belong_to_the_section()
    {
        var map = SourceMap.Parse(Sample);

        map.TryGetLines(0x1000, null, out int first, out int last).Should().BeTrue();
        (first, last).Should().Be((6, 7));
        map.TryGetObject(8, out _).Should().BeFalse();
        map.TryGetObject(9, out _).Should().BeFalse();
    }

    [Fact]
    public void A_line_is_owned_by_the_object_whose_section_contains_it()
    {
        var map = SourceMap.Parse(Sample);

        map.TryGetObject(6, out SourceObject header).Should().BeTrue();
        header.Should().Be(new SourceObject(0x1000, null));
        map.TryGetObject(7, out SourceObject entry).Should().BeTrue();
        entry.Should().Be(new SourceObject(0x1000, null));
        map.TryGetObject(14, out SourceObject sub).Should().BeTrue();
        sub.Should().Be(new SourceObject(0x1018, 0));
    }

    [Fact]
    public void A_line_outside_object_sections_belongs_to_no_object()
    {
        var map = SourceMap.Parse(Sample);

        foreach (int line in new[] { 1, 2, 3, 4, 5, 15, 16, 0, -1, 19, 400 })
        {
            map.TryGetObject(line, out _).Should().BeFalse($"line {line}");
        }
    }

    [Theory]
    [InlineData("[1018sub1]", 0x1018, 1)]
    [InlineData("[1018sub01]", 0x1018, 1)]
    [InlineData("[1018Sub1]", 0x1018, 1)]
    [InlineData("[1018SUB0A]", 0x1018, 10)]
    [InlineData("[1018subFF]", 0x1018, 255)]
    [InlineData("[  1018sub1  ]", 0x1018, 1)]
    [InlineData("  [1018sub1] ; trailing comment", 0x1018, 1)]
    [InlineData("[60ff]", 0x60FF, null)]
    [InlineData("[60FF]", 0x60FF, null)]
    public void Spellings_of_an_object_section_name_map_to_the_same_address(string header, int index, int? subIndex)
    {
        var map = SourceMap.Parse(header + "\nParameterName=x\n");

        map.TryGetLines((ushort)index, (byte?)subIndex, out int first, out int last).Should().BeTrue();
        (first, last).Should().Be((1, 2));
    }

    [Theory]
    [InlineData("[1018Name]")]
    [InlineData("[1018Value]")]
    [InlineData("[1018Denotation]")]
    [InlineData("[1018ObjectLinks]")]
    [InlineData("[1018denotation]")]
    public void Companion_sections_belong_to_their_object(string header)
    {
        var map = SourceMap.Parse(header + "\nNrOfEntries=1\n1=x\n");

        map.TryGetObject(2, out SourceObject address).Should().BeTrue();
        address.Should().Be(new SourceObject(0x1018, null));
        map.Sections[0].IsPrimary.Should().BeFalse();
    }

    [Fact]
    public void An_objects_own_section_wins_over_its_companions()
    {
        var map = SourceMap.Parse("[1018Name]\nNrOfEntries=0\n[1018]\nParameterName=Identity\n");

        map.TryGetLines(0x1018, null, out int first, out int last).Should().BeTrue();
        (first, last).Should().Be((3, 4));
    }

    [Fact]
    public void An_object_that_has_only_a_companion_section_is_found_there()
    {
        var map = SourceMap.Parse("[1018Value]\nNrOfEntries=0\n");

        map.TryGetLines(0x1018, null, out int first, out _).Should().BeTrue();
        first.Should().Be(1);
    }

    [Fact]
    public void The_first_of_two_equal_sections_answers()
    {
        var map = SourceMap.Parse("[1000]\na=1\n[1000]\na=2\n");

        map.TryGetLines(0x1000, null, out int first, out int last).Should().BeTrue();
        (first, last).Should().Be((1, 2));
    }

    [Theory]
    [InlineData("[FileInfo]")]
    [InlineData("[DeviceInfo]")]
    [InlineData("[MandatoryObjects]")]
    [InlineData("[1018subZ]")]
    [InlineData("[1018sub123]")]
    [InlineData("[1018Other]")]
    [InlineData("[101]")]
    [InlineData("[12345]")]
    [InlineData("[G018]")]
    public void Sections_that_are_no_object_are_kept_without_an_address(string header)
    {
        var map = SourceMap.Parse(header + "\nkey=value\n");

        map.Sections.Should().ContainSingle().Which.Object.Should().BeNull();
        map.TryGetObject(2, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("[1000]\na=1\nb=2")]
    [InlineData("[1000]\na=1\nb=2\n")]
    [InlineData("[1000]\r\na=1\r\nb=2\r\n")]
    public void The_last_section_ends_at_the_end_of_the_file_with_or_without_a_final_line_break(string text)
    {
        var map = SourceMap.Parse(text);

        map.TryGetLines(0x1000, null, out int first, out int last).Should().BeTrue();
        (first, last).Should().Be((1, 3));
        map.LineCount.Should().Be(3);
    }

    [Fact]
    public void CRLF_LF_and_CR_give_the_same_lines()
    {
        string lf = "[1000]\na=1\n\n[1001]\nb=2\n";

        SourceMap.SplitLines(lf).Should().Equal("[1000]", "a=1", "", "[1001]", "b=2");
        SourceMap.SplitLines(lf.Replace("\n", "\r\n", StringComparison.Ordinal)).Should().Equal(SourceMap.SplitLines(lf));
        SourceMap.SplitLines(lf.Replace("\n", "\r", StringComparison.Ordinal)).Should().Equal(SourceMap.SplitLines(lf));
        SourceMap.Parse(lf.Replace("\n", "\r\n", StringComparison.Ordinal)).Sections.Should().Equal(SourceMap.Parse(lf).Sections);
    }

    [Fact]
    public void Empty_text_has_no_lines_and_no_sections()
    {
        SourceMap.SplitLines(string.Empty).Should().BeEmpty();
        SourceMap.Parse(string.Empty).Sections.Should().BeEmpty();
        SourceMap.Parse(string.Empty).TryGetObject(1, out _).Should().BeFalse();
        SourceMap.Empty.TryGetLines(0x1000, null, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void Text_before_the_first_section_and_a_comment_that_looks_like_a_header_are_ignored()
    {
        var map = SourceMap.Parse("key=1\n; [1000]\n[1001]\na=1\n");

        map.Sections.Should().ContainSingle().Which.Name.Should().Be("1001");
    }

    [Fact]
    public void An_unknown_object_is_not_found()
    {
        var map = SourceMap.Parse(Sample);

        map.TryGetLines(0x2000, null, out _, out _).Should().BeFalse();
        map.TryGetLines(0x2000, 1, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void A_compact_sub_object_is_found_at_its_line_in_a_companion_list()
    {
        var map = SourceMap.Parse("[2100]\nParameterName=Limits\nCompactSubObj=3\n\n[2100Name]\nNrOfEntries=2\n1=Lower\n0x2=Upper\n\n[2100Value]\nNrOfEntries=1\n1=5\n");

        map.TryGetLines(0x2100, 1, out int first, out int last).Should().BeTrue();
        (first, last).Should().Be((7, 7), "the first list that names the sub-index wins");
        map.TryGetLines(0x2100, 2, out first, out last).Should().BeTrue();
        (first, last).Should().Be((8, 8));

        map.TryGetObject(7, out SourceObject address).Should().BeTrue();
        address.Should().Be(new SourceObject(0x2100, 1));
        map.TryGetObject(12, out address).Should().BeTrue();
        address.Should().Be(new SourceObject(0x2100, 1));
        map.TryGetObject(6, out address).Should().BeTrue();
        address.Should().Be(new SourceObject(0x2100, null), "NrOfEntries is the object's line");
    }

    [Fact]
    public void A_sub_object_without_lines_of_its_own_is_found_at_its_object()
    {
        var map = SourceMap.Parse("[2100]\nParameterName=Limits\nCompactSubObj=3\n");

        map.TryGetLines(0x2100, 3, out int first, out int last).Should().BeTrue();
        (first, last).Should().Be((1, 3));
        map.TryGetLines(0x2101, 1, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void Numbered_keys_of_ObjectLinks_are_links_not_sub_indices()
    {
        var map = SourceMap.Parse("[1018]\nParameterName=Identity\n\n[1018ObjectLinks]\nObjectLinks=1\n1=0x2000\n");

        map.TryGetObject(6, out SourceObject address).Should().BeTrue();
        address.Should().Be(new SourceObject(0x1018, null));
    }
}
