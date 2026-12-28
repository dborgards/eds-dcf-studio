using EdsDcfNet;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>
/// Saving an opened file whose object dictionary got objects or lost them: the new or removed
/// sections and the list lines change, and nothing else.
/// </summary>
public sealed partial class SaveStructureTests : IDisposable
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
    public async Task An_added_DOMAIN_and_DEFTYPE_are_written_with_their_keys(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        string[] findings = [.. Findings(opened)];
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(0x2001, "Firmware", CanOpenObjectType.Domain, 0)).Apply();
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(0x60, "Own type", CanOpenObjectType.DefType, CanOpenDataType.Unsigned32)).Apply();

        string after = await SaveAndReadBack(opened, name);

        Findings(opened).Should().BeEquivalentTo(findings, "the file validates as before");
        (_, List<string> added) = Differences(before, after);
        added.Should().Contain(["2=0x2001", "[2001]", "ObjectType=0x2", "DataType=0xF", "AccessType=rw"])
            .And.Contain(["[60]", "ObjectType=0x5", "DataType=0x7", "AccessType=ro"])
            .And.Contain(l => l.EndsWith("=0x60", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("crlf.xdd")]
    [InlineData("crlf.xdc")]
    public async Task An_XML_file_takes_a_DOMAIN_and_a_DEFTYPE(string name)
    {
        string path = Path.Join(_directory, name);
        File.Copy(RoundTripCorpus.Get(name).Path, path);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(0x2001, "Firmware", CanOpenObjectType.Domain, 0)).Apply();
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(0x60, "Own type", CanOpenObjectType.DefType, CanOpenDataType.Unsigned32)).Apply();

        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        ObjectDictionary read = (await _service.OpenAsync(path, TestContext.Current.CancellationToken)).ObjectDictionary;
        read.Objects[0x2001].ObjectType.Should().Be(CanOpenObjectType.Domain);
        read.Objects[0x60].ObjectType.Should().Be(CanOpenObjectType.DefType);
        read.Objects[0x60].DataType.Should().Be(CanOpenDataType.Unsigned32);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task An_added_DEFSTRUCT_is_written_with_its_members(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        string[] findings = [.. Findings(opened)];
        AddStructure(opened);

        string after = await SaveAndReadBack(opened, name);

        Findings(opened).Should().BeEquivalentTo(findings, "the file validates as before");
        (_, List<string> added) = Differences(before, after);
        added.Should().Contain(["[60]", "ObjectType=0x6", "SubNumber=3", "[60sub1]", "[60sub2]", "DataType=0x6", "DefaultValue=0x0007", "DefaultValue=0x0008"]);
    }

    [Theory]
    [InlineData("crlf.xdd")]
    [InlineData("crlf.xdc")]
    public async Task An_XML_file_takes_a_DEFSTRUCT(string name)
    {
        string path = Path.Join(_directory, name);
        File.Copy(RoundTripCorpus.Get(name).Path, path);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        AddStructure(opened);

        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        CanOpenObject read = (await _service.OpenAsync(path, TestContext.Current.CancellationToken)).ObjectDictionary.Objects[0x60];
        read.ObjectType.Should().Be(CanOpenObjectType.DefStruct);
        (StructureDefinition.MemberType(read, 1), StructureDefinition.MemberType(read, 2)).Should().Be((CanOpenDataType.Unsigned32, CanOpenDataType.Real32));
    }

    private static void AddStructure(DeviceDocument document)
    {
        CanOpenObject structure = ObjectStructure.CreateObject(0x60, "Sample", CanOpenObjectType.DefStruct, 0);
        ObjectStructure.AddObject(document, structure).Apply();
        ObjectStructure.AddSubObject(document, structure, "Time", CanOpenDataType.Unsigned32).Apply();
        ObjectStructure.AddSubObject(document, structure, "Value", CanOpenDataType.Unsigned8).Apply();
        StructureDefinition.ChangeMemberType(document, 0x60, 2, CanOpenDataType.Real32).Apply();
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
    public async Task A_sub_object_added_above_a_gap_is_read_back_and_changes_its_section_and_the_counts(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        ObjectStructure.AddSubObject(opened, opened.ObjectDictionary.Objects[0x1018], "Extra", CanOpenDataType.Unsigned32, 0x12).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        removed.Where(l => l.Length > 0).Select(l => l.Split('=')[0]).Should().BeEquivalentTo(
            "SubNumber", "DefaultValue", "ModificationDate", "ModificationTime");
        added.Where(l => l.Length > 0).Select(l => l.TrimEnd()).Should().BeEquivalentTo(
            "[1018sub12]", "ParameterName=Extra", "ObjectType=0x7", "DataType=0x7", "AccessType=rw", "PDOMapping=0",
            "SubNumber=4", "DefaultValue=18", DateLine, TimeLine);
        CanOpenObject identity = (await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken)).ObjectDictionary.Objects[0x1018];
        identity.SubNumber.Should().Be(4);
        identity.SubObjects.Keys.Should().BeEquivalentTo([(byte)0, (byte)1, (byte)2, (byte)0x12]);
        identity.SubObjects[0x12].ParameterName.Should().Be("Extra");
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

    // Why ObjectStructure offers no change of the sub-objects of a compact object: the library
    // would make them up again from the object, and refuses the text.
    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task EdsDcfNet_refuses_the_removal_of_a_compact_sub_object_and_the_file_stays(string name, bool isConfiguration)
    {
        (DeviceDocument opened, _) = await OpenText(name, await TextWithCompact(isConfiguration));
        byte[] before = await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x2100].SubObjects.Remove(2).Should().BeTrue();

        DeviceDocumentException refused = (await FluentActions
            .Invoking(() => _service.SaveAsync(opened, opened.FilePath!, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<DeviceDocumentException>()).Which;

        refused.Error.Should().Be(DeviceDocumentError.Unwritable);
        refused.InnerException.Should().BeAssignableTo<WriteException>().Which.Message.Should().Contain("0x2100:02");
        (await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken)).Should().Equal(before);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task A_moved_object_is_gone_from_the_old_index_with_the_comment_lines_directly_above_it(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        bool hasSection = before.Contains("[1017]", StringComparison.Ordinal);
        ObjectStructure.MoveObject(opened, 0x1017, 0x2017).Apply();

        string after = await SaveAndReadBack(opened, name);

        (List<string> removed, List<string> added) = Differences(before, after);
        removed.Where(l => l.StartsWith('[')).Should().HaveCount(hasSection ? 1 : 0);
        added.Where(l => l.StartsWith('[')).Should().Equal("[2017]");
        (List<string> changedFrom, List<string> changedTo) = Differences(
            WithoutSectionsOf(before, "1017"), WithoutSectionsOf(after, "2017"));

        // Apart from the sections of the object, only the two lists and the stamp change, and the
        // comment lines directly above the section, which belong to it for EdsDcfNet, are gone.
        string[] above = CommentsDirectlyAbove(before, "[1017]");
        above.Should().HaveCount(name == "comments.eds" ? 1 : 0);
        above.Except(changedFrom).Should().BeEmpty();
        SplitLines(after).Intersect(above).Should().BeEmpty();
        changedFrom.Where(l => l.Length > 0 && !above.Contains(l)).Should().OnlyContain(l =>
            l.StartsWith("SupportedObjects=", StringComparison.Ordinal) || l.Contains("=0x", StringComparison.Ordinal)
            || l.StartsWith("Modification", StringComparison.Ordinal));
        changedTo.Where(l => l.Length > 0).Select(l => l.TrimEnd()).Should().OnlyContain(l =>
            l == "SupportedObjects=2" || l == "1=0x6000" || l == "2=0x6040" || l == "2=0x2017" || l == DateLine || l == TimeLine);
        added.Select(l => l.TrimEnd()).Should().Contain(["SupportedObjects=2", "2=0x2017", DateLine, TimeLine]);
    }

    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task A_moved_object_with_sub_objects_takes_its_sections_along_and_leaves_every_other_line(string name)
    {
        (DeviceDocument opened, string before) = await OpenText(name, await TextWithRecord(name));
        ObjectStructure.MoveObject(opened, 0x2100, 0x6100).Apply();

        string after = await SaveAndReadBack(opened, name);

        // Apart from the sections of the object, only the list lines and the stamp change.
        (List<string> removed, List<string> added) = Differences(WithoutSectionsOf(before, "2100"), WithoutSectionsOf(after, "6100"));
        removed.Where(l => l.Length > 0).Should().BeEquivalentTo(
            "SupportedObjects=3", "SupportedObjects=2", "2=0x2100",
            Stamp(before, "ModificationDate="), Stamp(before, "ModificationTime="));
        added.Where(l => l.Length > 0).Should().BeEquivalentTo("SupportedObjects=4", "4=0x6100", "SupportedObjects=1", DateLine, TimeLine);
        after.Should().NotContain("[2100");
        SplitLines(after).Where(l => l.StartsWith("[61", StringComparison.Ordinal))
            .Should().Equal("[6100]", "[6100sub0]", "[6100sub1]", "[6100sub2]", "[6100ObjectLinks]");
        SplitLines(after).Should().Contain(["VendorKey=kept", "Unknown=2", "1=0x1017"]);
        CanOpenObject moved = (await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken)).ObjectDictionary.Objects[0x6100];
        moved.ObjectLinks.Should().Equal((ushort)0x1017);
        moved.SubObjects.Keys.Should().BeEquivalentTo([(byte)0, (byte)1, (byte)2]);
    }

    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task A_moved_compact_object_keeps_what_its_extra_sections_say(string name, bool isConfiguration)
    {
        (DeviceDocument opened, _) = await OpenText(name, await TextWithCompact(isConfiguration));
        ObjectStructure.MoveObject(opened, 0x2100, 0x2101).Apply();

        string after = await SaveAndReadBack(opened, name);

        after.Should().Contain("[2101]").And.Contain("[2101Name]").And.NotContain("2100");
        CanOpenObject moved = (await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken)).ObjectDictionary.Objects[0x2101];
        moved.SubObjects[1].ParameterName.Should().Be("first");
        if (isConfiguration)
        {
            moved.SubObjects[2].ParameterValue.Should().Be("42");
        }
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task A_moved_sub_object_changes_its_section_and_sub_index_0_only(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        ObjectStructure.MoveSubObject(opened, opened.ObjectDictionary.Objects[0x1018], 2, 0xFE).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        removed.Where(l => l.StartsWith('[')).Should().ContainSingle().Which.Should().BeEquivalentTo("[1018sub2]");
        added.Where(l => l.StartsWith('[')).Should().ContainSingle().Which.Should().BeEquivalentTo("[1018subFE]");
        removed.Where(l => l.Length > 0 && !l.StartsWith('[')).Should().OnlyContain(l =>
            SectionLines(before, "1018sub2").Contains(l) || l.StartsWith("DefaultValue=", StringComparison.Ordinal) || l.StartsWith("Modification", StringComparison.Ordinal));
        added.Select(l => l.TrimEnd()).Should().Contain("DefaultValue=254").And.NotContain(l => l.StartsWith("SubNumber", StringComparison.Ordinal));
        (await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken))
            .ObjectDictionary.Objects[0x1018].SubObjects.Keys.Should().BeEquivalentTo([(byte)0, (byte)1, (byte)0xFE]);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task A_duplicated_sub_object_adds_its_section_and_changes_the_counts(string name)
    {
        (DeviceDocument opened, string before) = await Open(name);
        ObjectStructure.DuplicateSubObject(opened, opened.ObjectDictionary.Objects[0x1018], 1).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        removed.Where(l => l.Length > 0).Select(l => l.Split('=')[0]).Should().BeEquivalentTo(
            "SubNumber", "DefaultValue", "ModificationDate", "ModificationTime");
        added.Where(l => l.StartsWith('[')).Should().ContainSingle().Which.Should().BeEquivalentTo("[1018sub3]");
        added.Select(l => l.TrimEnd()).Should().Contain(["SubNumber=4", "DefaultValue=3", DateLine, TimeLine]);
        CanOpenObject identity = (await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken)).ObjectDictionary.Objects[0x1018];
        identity.SubObjects[3].ParameterName.Should().Be(identity.SubObjects[1].ParameterName);
        identity.SubObjects[3].DefaultValue.Should().Be(identity.SubObjects[1].DefaultValue);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task Taking_a_move_or_a_duplicate_of_a_sub_object_back_saves_nothing(string name)
    {
        (DeviceDocument opened, _) = await Open(name);
        byte[] before = await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        CanOpenObject identity = opened.ObjectDictionary.Objects[0x1018];
        List<StructureChange> changes = [];
        Func<StructureChange>[] steps =
        [
            () => ObjectStructure.MoveObject(opened, 0x1017, 0x2017),
            () => ObjectStructure.MoveSubObject(opened, identity, 1, 7),
            () => ObjectStructure.DuplicateSubObject(opened, identity, 2),
        ];

        // Each change is made only once the one before it is applied.
        foreach (StructureChange change in steps.Select(make => make()))
        {
            change.Apply();
            changes.Add(change);
        }

        foreach (StructureChange change in Enumerable.Reverse(changes))
        {
            change.Revert();
        }

        await _service.SaveAsync(opened, opened.FilePath!, TestContext.Current.CancellationToken);

        (await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken)).Should().Equal(before);
    }

    // The two library behaviours behind ObjectStructure.CanMoveObject. When one of these fails,
    // more objects can be allowed to move.
    [Fact]
    public void EdsDcfNet_leaves_the_sections_it_keeps_as_text_behind_when_an_object_gets_another_index()
    {
        string text = Lf() + "\n[2000Name]\nNrOfEntries=0\n";
        ElectronicDataSheet model = CanOpenFile.Eds.ReadString(text);
        CanOpenObject original = model.ObjectDictionary.Objects[0x2000];
        model.ObjectDictionary.Objects.Remove(0x2000);
        model.ObjectDictionary.Objects.Add(0x2001, ObjectCopy.To(original, 0x2001));
        model.ObjectDictionary.ManufacturerObjects[0] = 0x2001;

        CanOpenFile.Eds.UpdateString(text, model).Should().Contain("[2001]").And.Contain("[2000Name]");
    }

    [Fact]
    public void EdsDcfNet_drops_an_unknown_key_of_an_ObjectLinks_section_it_writes_anew()
    {
        string text = Lf().Replace("[2000]\n", "[2000ObjectLinks]\nObjectLinks=1\n1=0x1017\nVendor=x\n\n[2000]\n", StringComparison.Ordinal);
        ElectronicDataSheet model = CanOpenFile.Eds.ReadString(text);
        CanOpenObject original = model.ObjectDictionary.Objects[0x2000];
        model.ObjectDictionary.Objects.Remove(0x2000);
        model.ObjectDictionary.Objects.Add(0x2001, ObjectCopy.To(original, 0x2001));
        model.ObjectDictionary.ManufacturerObjects[0] = 0x2001;
        model.AdditionalSections.Remove("2000ObjectLinks");

        CanOpenFile.Eds.UpdateString(text, model).Should().Contain("[2001ObjectLinks]").And.NotContain("Vendor=x");
    }

    // For EdsDcfNet the comment lines directly above a header, without a blank line between, are
    // part of the section, as are those inside it and after its last key. A moved section is a
    // removed and a new one to it, and comments are not part of the model.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EdsDcfNet_takes_the_comment_lines_of_a_removed_or_moved_section_with_it(bool move)
    {
        // 2100h is not the only manufacturer object: an emptied list would go with its own comments.
        string text = Lf().Replace("SupportedObjects=1\n1=0x2000", "SupportedObjects=2\n1=0x2000\n2=0x2100", StringComparison.Ordinal)
            + "\n; apart\n\n; in front\n[2100]\n; inside\nParameterName=Next\nObjectType=0x7\nDataType=0x0007\nAccessType=rw\nPDOMapping=0\n; after\n";
        (DeviceDocument opened, _) = await OpenText("comment.eds", text);
        (move ? ObjectStructure.MoveObject(opened, 0x2100, 0x2101) : ObjectStructure.RemoveObject(opened, 0x2100)).Apply();

        SplitLines(await SaveAndReadBack(opened, "comment.eds")).Where(l => l.StartsWith(';')).Should().Equal("; apart");
    }

    // A RECORD with keys the studio does not know and object links, as sections of lf.eds or lf.dcf.
    private const string Record =
        "[2100]\nParameterName=Pair\nObjectType=0x9\nSubNumber=3\nVendorKey=kept\n\n"
        + "[2100sub0]\nParameterName=Count\nObjectType=0x7\nDataType=0x0005\nAccessType=ro\nDefaultValue=2\nPDOMapping=0\n\n"
        + "[2100sub1]\nParameterName=Left\nObjectType=0x7\nDataType=0x0007\nAccessType=rw\nPDOMapping=0\n\n"
        + "[2100sub2]\nParameterName=Right\nObjectType=0x7\nDataType=0x0007\nAccessType=rw\nPDOMapping=0\nUnknown=2\n\n"
        + "[2100ObjectLinks]\nObjectLinks=1\n1=0x1017\n";

    private static async Task<string> TextWithRecord(string name)
        => (await File.ReadAllTextAsync(RoundTripCorpus.Get(name).Path, TestContext.Current.CancellationToken))
            .Replace("SupportedObjects=1\n1=0x2000", "SupportedObjects=2\n1=0x2000\n2=0x2100", StringComparison.Ordinal)
            + "\n" + Record;

    private static async Task<string> TextWithCompact(bool isConfiguration)
        => (await File.ReadAllTextAsync(
                RoundTripCorpus.Get(isConfiguration ? "lf.dcf" : "lf.eds").Path, TestContext.Current.CancellationToken))
            .Replace("SupportedObjects=1\n1=0x2000", "SupportedObjects=2\n1=0x2000\n2=0x2100", StringComparison.Ordinal)
            + "\n[2100]\nParameterName=Compact\nObjectType=0x8\nDataType=0x0007\nAccessType=rw\nPDOMapping=0\nCompactSubObj=2\n"
            + "\n[2100Name]\nNrOfEntries=1\n1=first\n"
            + (isConfiguration ? "\n[2100Value]\nNrOfEntries=1\n2=42\n" : string.Empty);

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

    private DeviceDocument? _saved;

    // Saves, reads the file again and checks that it carries the model and validates as the model did.
    private async Task<string> SaveAndReadBack(DeviceDocument document, string name)
    {
        string path = Path.Join(_directory, name);

        // After a save the document that the save returned goes on, as in the application; it has the same model.
        DeviceDocument current = _saved is { } last && ReferenceEquals(last.ObjectDictionary, document.ObjectDictionary) ? last : document;
        DeviceDocument saved = _saved = await _service.SaveAsync(current, path, TestContext.Current.CancellationToken);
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

    // The text without the sections of one object: what a move must leave as it was.
    private static string WithoutSectionsOf(string text, string index)
    {
        bool inside = false;
        return string.Concat(SplitKeepingEndings(text).Where(line =>
        {
            if (line.TrimStart().StartsWith('['))
            {
                inside = line.TrimStart().StartsWith("[" + index, StringComparison.OrdinalIgnoreCase);
            }

            return !inside;
        }));
    }

    // The comment lines before a header, up to the next blank line or line of another kind.
    private static string[] CommentsDirectlyAbove(string text, string header)
    {
        string[] lines = SplitLines(text);
        int at = Array.FindIndex(lines, l => l.TrimStart().StartsWith(header, StringComparison.Ordinal));
        return at < 0 ? [] : [.. lines[..at].Reverse().TakeWhile(l => l.TrimStart().StartsWith(';')).Reverse()];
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
