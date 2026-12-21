using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>
/// Saving an opened file whose object dictionary got objects or lost them: the new or removed
/// sections and the list lines change, and nothing else.
/// </summary>
public sealed class SaveStructureTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 3, 4, 15, 6, 0, TimeSpan.Zero);

    private const string DateLine = "ModificationDate=03-04-2027";
    private const string TimeLine = "ModificationTime=03:06PM";

    private static readonly string[] NewVarSection =
        ["ParameterName=New speed", "ObjectType=0x7", "DataType=0x7", "AccessType=rw", "PDOMapping=0"];

    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new(new Clock(Now));

    public SaveStructureTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    public static TheoryData<string> IniNames() => SaveOpenedDocumentTests.IniNames();

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task An_added_object_adds_its_section_and_its_list_line(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        string[] findings = [.. Findings(opened)];
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(0x2001, "New speed", CanOpenObjectType.Var, CanOpenDataType.Unsigned32)).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        Findings(opened).Should().BeEquivalentTo(findings, "the file validates as before");

        removed.Where(l => l.Length > 0).Should().BeEquivalentTo(
            "SupportedObjects=1", Stamp(before, "ModificationDate="), Stamp(before, "ModificationTime="));
        added.Where(l => l.Length > 0).Should().BeEquivalentTo(
            [DateLine, TimeLine, "SupportedObjects=2", "2=0x2001", "[2001]", .. NewVarSection]);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task An_added_array_with_an_element_adds_three_sections(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        CanOpenObject array = ObjectStructure.CreateObject(0x6100, "Speeds", CanOpenObjectType.Array, 0);
        ObjectStructure.AddObject(opened, array).Apply();
        ObjectStructure.AddSubObject(opened, array, "Speed 1", CanOpenDataType.Integer16).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        removed.Where(l => l.Length > 0).Should().BeEquivalentTo(
            "SupportedObjects=3", Stamp(before, "ModificationDate="), Stamp(before, "ModificationTime="));
        added.Where(l => l.StartsWith('[')).Should().Equal("[6100]", "[6100sub0]", "[6100sub1]");
        added.Should().Contain(["SupportedObjects=4", "4=0x6100", "SubNumber=2", "ParameterName=Highest sub-index supported", "DefaultValue=1", "DataType=0x3"]);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task A_removed_object_takes_its_sections_and_its_list_line_with_it(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        ObjectStructure.RemoveObject(opened, 0x1018).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        removed.Where(l => l.StartsWith('[')).Select(l => l.ToUpperInvariant())
            .Should().Equal("[1018]", "[1018SUB0]", "[1018SUB1]", "[1018SUB2]");

        // Everything else that goes is a line of the four sections, the list entry and its count, and the stamp.
        removed.Where(l => l.Length > 0 && !l.StartsWith('[')).Should().OnlyContain(l =>
            SectionLines(before, "1018").Contains(l)
            || l.TrimEnd() == "3=0x1018" || l == "SupportedObjects=3" || l.StartsWith("Modification", StringComparison.Ordinal));
        added.Where(l => l.Length > 0).Should().BeEquivalentTo("SupportedObjects=2", DateLine, TimeLine);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task Removing_from_the_middle_of_a_list_numbers_the_entries_after_it_again(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        bool hasSection = before.Contains("[1017]", StringComparison.Ordinal);
        ObjectStructure.RemoveObject(opened, 0x1017).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        removed.Count(l => l.StartsWith('[')).Should().Be(hasSection ? 1 : 0);
        // Trailing white space of a rewritten line stays.
        added.Where(l => l.Length > 0).Select(l => l.TrimEnd())
            .Should().BeEquivalentTo("SupportedObjects=2", "1=0x6000", "2=0x6040", DateLine, TimeLine);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task A_removed_sub_object_takes_its_section_and_changes_the_counts(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        ObjectStructure.RemoveSubObject(opened, opened.ObjectDictionary.Objects[0x1018], 2).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        removed.Where(l => l.StartsWith('[')).Should().ContainSingle().Which.Should().BeEquivalentTo("[1018sub2]");
        added.Where(l => l.Length > 0).Select(l => l.TrimEnd()).Should().BeEquivalentTo(
            "SubNumber=2", "DefaultValue=1", DateLine, TimeLine);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task A_duplicate_is_written_with_everything_the_original_says(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        ObjectStructure.AddObject(opened, ObjectCopy.To(opened.ObjectDictionary.Objects[0x1018], 0x2018)).Apply();
        ObjectStructure.AddObject(opened, ObjectCopy.To(opened.ObjectDictionary.Objects[0x1017], 0x2017)).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        removed.Where(l => l.Length > 0).Should().OnlyContain(l => l == "SupportedObjects=1" || l.StartsWith("Modification", StringComparison.Ordinal));
        added.Where(l => l.StartsWith('[')).Should().Equal("[2017]", "[2018]", "[2018sub0]", "[2018sub1]", "[2018sub2]");
        if (opened.Configuration is not null && opened.ObjectDictionary.Objects[0x1017].ParameterValue is { } configured)
        {
            added.Should().Contain("ParameterValue=" + configured);
        }
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task Taking_a_change_back_saves_nothing(string name)
    {
        (DeviceDocument opened, _) = await Open(name);
        byte[] before = await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        StructureChange[] changes =
        [
            ObjectStructure.RemoveObject(opened, 0x1017),
            ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(0x2001, "New", CanOpenObjectType.Record, 0)),
            ObjectStructure.RemoveSubObject(opened, opened.ObjectDictionary.Objects[0x1018], 1),
        ];
        foreach (StructureChange change in changes)
        {
            change.Apply();
        }

        foreach (StructureChange change in changes.Reverse())
        {
            change.Revert();
        }

        await _service.SaveAsync(opened, opened.FilePath!, TestContext.Current.CancellationToken);

        (await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken)).Should().Equal(before);
    }

    [Fact]
    public async Task A_file_without_a_final_line_ending_stays_without_one()
    {
        (DeviceDocument opened, string before) = await Open("formatting.eds");
        before.Should().NotEndWith("\n");
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(0x2001, "New speed", CanOpenObjectType.Var, CanOpenDataType.Unsigned32)).Apply();

        (await SaveAndReadBack(opened, "formatting.eds")).Should().NotEndWith("\n");
    }

    [Fact]
    public async Task A_removed_object_takes_its_object_links_along()
    {
        (DeviceDocument opened, string before) = await OpenText("links.eds", Lf().Replace(
            "[2000]\n", "[2000ObjectLinks]\nObjectLinks=1\n1=0x1017\n\n[2000]\n", StringComparison.Ordinal));
        StructureChange change = ObjectStructure.RemoveObject(opened, 0x2000);
        change.Apply();

        string after = await SaveAndReadBack(opened, "links.eds");

        after.Should().NotContain("2000").And.NotContain("ObjectLinks");
        change.Revert();
        opened.ObjectDictionary.Objects[0x2000].ObjectLinks.Should().Equal((ushort)0x1017);
        opened.DataSheet!.AdditionalSections.Keys.Should().Contain("2000ObjectLinks");
        before.Should().Contain("[2000ObjectLinks]");
    }

    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task A_compact_object_is_duplicated_and_removed_with_its_lists(string name, bool isConfiguration)
    {
        string text = await File.ReadAllTextAsync(
            RoundTripCorpus.Get(isConfiguration ? "lf.dcf" : "lf.eds").Path, TestContext.Current.CancellationToken);
        text = text.Replace("SupportedObjects=1\n1=0x2000", "SupportedObjects=2\n1=0x2000\n2=0x2100", StringComparison.Ordinal)
            + "\n[2100]\nParameterName=Compact\nObjectType=0x8\nDataType=0x0007\nAccessType=rw\nPDOMapping=0\nCompactSubObj=2\n"
            + "\n[2100Name]\nNrOfEntries=1\n1=first\n"
            + (isConfiguration ? "\n[2100Value]\nNrOfEntries=1\n2=42\n" : string.Empty);
        (DeviceDocument opened, _) = await OpenText(name, text);
        StructureChange duplicate = ObjectStructure.AddObject(opened, ObjectCopy.To(opened.ObjectDictionary.Objects[0x2100], 0x2101));
        duplicate.Apply();

        string after = await SaveAndReadBack(opened, name);

        after.Should().Contain("[2101]").And.Contain("[2101Name]");
        duplicate.Revert();
        ObjectStructure.RemoveObject(opened, 0x2100).Apply();

        (await SaveAndReadBack(opened, name)).Should().NotContain("2100").And.NotContain("Compact");
    }

    // The library limitation behind ObjectStructure.IsCompact: the change is dropped without a word.
    // When this fails, sub-objects of compact objects can be allowed.
    [Fact]
    public async Task EdsDcfNet_drops_the_removal_of_a_compact_sub_object_without_an_error()
    {
        string text = Lf().Replace("SupportedObjects=1\n1=0x2000", "SupportedObjects=2\n1=0x2000\n2=0x2100", StringComparison.Ordinal)
            + "\n[2100]\nParameterName=Compact\nObjectType=0x8\nDataType=0x0007\nAccessType=rw\nPDOMapping=0\nCompactSubObj=2\n";
        ElectronicDataSheet model = CanOpenFile.Eds.ReadString(text);
        model.ObjectDictionary.Objects[0x2100].SubObjects.Remove(2).Should().BeTrue();

        CanOpenFile.Eds.UpdateString(text, model).Should().Be(text);
    }

    private static string Lf() => File.ReadAllText(RoundTripCorpus.Get("lf.eds").Path);

    private async Task<(DeviceDocument Document, string Text)> Open(string name)
    {
        string path = Path.Join(_directory, name);
        File.Copy(RoundTripCorpus.Get(name).Path, path);
        DeviceDocument document = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        return (document, document.SourceText!);
    }

    private async Task<(DeviceDocument Document, string Text)> OpenText(string name, string text)
    {
        string path = Path.Join(_directory, name);
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        return (await _service.OpenAsync(path, TestContext.Current.CancellationToken), text);
    }

    // Saves, reads the file again and checks that it carries the model and validates as the model did.
    private async Task<string> SaveAndReadBack(DeviceDocument document, string name)
    {
        string path = Path.Join(_directory, name);
        DeviceDocument saved = await _service.SaveAsync(document, path, TestContext.Current.CancellationToken);
        DeviceDocument reopened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        Canonical(reopened).Should().Be(Canonical(saved));
        reopened.SourceText.Should().Be(saved.SourceText);
        Findings(reopened).Should().BeEquivalentTo(Findings(saved));
        return saved.SourceText!;
    }

    // What the model says, in the library's own order and spelling.
    private static string Canonical(DeviceDocument document)
        => document.DataSheet is { } sheet
            ? CanOpenFile.Eds.WriteToString(sheet)
            : CanOpenFile.Dcf.WriteToString(document.Configuration!);

    private IEnumerable<string> Findings(DeviceDocument document) => _service.Validate(document).Select(i => i.ToString()!);

    // The lines of the sections of one object in the text.
    private static HashSet<string> SectionLines(string text, string index)
    {
        HashSet<string> lines = [];
        bool inside = false;
        foreach (string line in SplitLines(text))
        {
            if (line.TrimStart().StartsWith('['))
            {
                inside = line.TrimStart().StartsWith("[" + index, StringComparison.OrdinalIgnoreCase);
            }

            if (inside)
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    private static string Stamp(string text, string key) => SplitLines(text).Single(l => l.StartsWith(key, StringComparison.Ordinal));

    private static string[] SplitLines(string text) => text.ReplaceLineEndings("\n").Split('\n');

    // The lines that are only before and only after, by the longest common subsequence. Lines are
    // compared with their endings, so that a changed ending counts as a changed line.
    internal static (List<string> Removed, List<string> Added) Differences(string before, string after)
    {
        string[] a = SplitKeepingEndings(before);
        string[] b = SplitKeepingEndings(after);
        int[,] common = new int[a.Length + 1, b.Length + 1];
        for (int i = a.Length - 1; i >= 0; i--)
        {
            for (int j = b.Length - 1; j >= 0; j--)
            {
                common[i, j] = a[i] == b[j] ? common[i + 1, j + 1] + 1 : Math.Max(common[i + 1, j], common[i, j + 1]);
            }
        }

        List<string> removed = [];
        List<string> added = [];
        for (int i = 0, j = 0; i < a.Length || j < b.Length;)
        {
            if (i < a.Length && j < b.Length && a[i] == b[j])
            {
                i++;
                j++;
            }
            else if (j == b.Length || (i < a.Length && common[i + 1, j] >= common[i, j + 1]))
            {
                removed.Add(a[i++].TrimEnd('\r', '\n'));
            }
            else
            {
                added.Add(b[j++].TrimEnd('\r', '\n'));
            }
        }

        return (removed, added);
    }

    // A last line without an ending is given one, so that appending after it does not count as a change of it;
    // SaveStructureTests.A_file_without_a_final_line_ending_stays_without_one looks at that.
    private static string[] SplitKeepingEndings(string text)
    {
        if (text.Length > 0 && text[^1] is not ('\r' or '\n'))
        {
            text += text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : text.Contains('\n', StringComparison.Ordinal) ? "\n" : "\r";
        }

        return [.. System.Text.RegularExpressions.Regex.Matches(text, "[^\r\n]*(\r\n|\r|\n)").Select(m => m.Value)];
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
