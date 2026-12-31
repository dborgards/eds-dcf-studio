using EdsDcfNet;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <content>Giving up the compact form of an object, and saving it as single sub-objects.</content>
public sealed partial class SaveStructureTests
{
    // [2100]: names with gaps and, in a DCF, configured values and a denotation. [2200] stays compact.
    private static async Task<string> TextWithTwoCompact(bool isConfiguration, int count = 4, string more = "")
        => (await File.ReadAllTextAsync(
                RoundTripCorpus.Get(isConfiguration ? "lf.dcf" : "lf.eds").Path, TestContext.Current.CancellationToken))
            .Replace("SupportedObjects=1\n1=0x2000", "SupportedObjects=3\n1=0x2000\n2=0x2100\n3=0x2200", StringComparison.Ordinal)
            + $"\n[2100]\nParameterName=Compact\nObjectType=0x8\nDataType=0x0007\nAccessType=rw\nDefaultValue=$NODEID+0x10\nPDOMapping=1\nObjFlags=0x1\nVendorKey=kept\n{more}CompactSubObj={count}\n"
            + "\n[2100Name]\nNrOfEntries=2\n1=first\n3=third\n"
            + (isConfiguration ? "\n[2100Value]\nNrOfEntries=2\n2=42\n4=0x30\n\n[2100Denotation]\nNrOfEntries=1\n3=pump\n" : string.Empty)
            + "\n[2200]\nParameterName=Other\nObjectType=0x8\nDataType=0x0005\nAccessType=ro\nPDOMapping=0\nCompactSubObj=2\n";

    // Every public property; the reader leaves a key that is not there empty where a new model has null.
    private static void AssertSame<T>(T actual, T expected)
        => actual.Should().BeEquivalentTo(expected, o => o
            .WithStrictOrdering()
            .Using<string>(c => (c.Subject ?? string.Empty).Should().Be(c.Expectation ?? string.Empty))
            .WhenTypeIs<string>());

    [Theory]
    [InlineData("compact.eds", false, 4)]
    [InlineData("compact.dcf", true, 4)]
    [InlineData("compact.eds", false, 254)]
    [InlineData("compact.dcf", true, 254)]
    public async Task An_expanded_object_is_saved_as_single_sections_and_reads_back_as_it_was(string name, bool isConfiguration, int count)
    {
        (DeviceDocument opened, string before) = await OpenText(name, await TextWithTwoCompact(isConfiguration, count));
        CanOpenObject compact = opened.ObjectDictionary.Objects[0x2100];
        CanOpenSubObject[] members = [.. compact.SubObjects.OrderBy(s => s.Key).Select(s => ObjectCopy.To(s.Value, s.Key))];
        members.Should().HaveCount(count + 1);
        members[1].ParameterName.Should().Be("first");
        members[2].ParameterName.Should().Be("Compact2");
        if (isConfiguration)
        {
            members[2].ParameterValue.Should().Be("42");
            members[3].Denotation.Should().Be("pump");
        }

        ObjectStructure.ExpandCompactObject(opened, 0x2100).Apply();
        string after = await SaveAndReadBack(opened, name);

        after.Should().NotContain("[2100Name]").And.NotContain("[2100Value]").And.NotContain("[2100Denotation]");
        SectionLines(after, "2100]").Should().Contain("SubNumber=" + (count + 1)).And.Contain("VendorKey=kept")
            .And.NotContain(l => l.StartsWith("CompactSubObj", StringComparison.Ordinal));
        after.Should().Contain("[2100sub0]").And.Contain($"[2100sub{count:X}]");
        SectionLines(after, "2200").Should().Contain("CompactSubObj=2");

        DeviceDocument reopened = await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        CanOpenObject read = reopened.ObjectDictionary.Objects[0x2100];
        read.CompactSubObj.Should().BeNull();
        AssertSame(read.SubObjects.OrderBy(s => s.Key).Select(s => s.Value), members);
        AssertSame(opened.ObjectDictionary.Objects[0x2100], read);

        // Saving once more changes nothing.
        await _service.SaveAsync(opened, opened.FilePath!, TestContext.Current.CancellationToken);
        (await File.ReadAllTextAsync(opened.FilePath!, TestContext.Current.CancellationToken)).Should().Be(after);

        // Only the sections of the object and the time stamp differ.
        (List<string> removed, List<string> added) = Differences(WithoutSectionsOf(before, "2100"), WithoutSectionsOf(after, "2100"));
        removed.Concat(added).Where(l => l.Length > 0).Should().OnlyContain(l => l.StartsWith("Modification", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task An_expansion_taken_back_saves_nothing_and_after_a_save_writes_the_compact_form_again(string name, bool isConfiguration)
    {
        (DeviceDocument opened, _) = await OpenText(name, await TextWithTwoCompact(isConfiguration, more: "LowLimit=1\n"));
        byte[] before = await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        CanOpenObject compact = opened.ObjectDictionary.Objects[0x2100];
        string canonical = Canonical(opened);

        StructureChange change = ObjectStructure.ExpandCompactObject(opened, 0x2100);
        change.Apply();
        change.Revert();

        opened.ObjectDictionary.Objects[0x2100].Should().BeSameAs(compact);
        Canonical(opened).Should().Be(canonical);
        await _service.SaveAsync(opened, opened.FilePath!, TestContext.Current.CancellationToken);
        (await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken)).Should().Equal(before);

        change.Apply();
        DeviceDocument saved = await _service.SaveAsync(opened, opened.FilePath!, TestContext.Current.CancellationToken);
        change.Revert();
        string after = await SaveAndReadBack(saved, name);

        after.Should().Contain("CompactSubObj=4").And.Contain("[2100Name]").And.NotContain("[2100sub");
        DeviceDocument reopened = await _service.OpenAsync(saved.FilePath!, TestContext.Current.CancellationToken);
        AssertSame(reopened.ObjectDictionary.Objects[0x2100], compact);
    }

    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task The_limits_of_a_compact_object_move_to_its_members(string name, bool isConfiguration)
    {
        (DeviceDocument opened, _) = await OpenText(
            name, await TextWithTwoCompact(isConfiguration, more: "LowLimit=1\nHighLimit=0xFF\n"));

        ObjectStructure.ExpandCompactObject(opened, 0x2100).Apply();
        await SaveAndReadBack(opened, name);

        DeviceDocument reopened = await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        CanOpenObject read = reopened.ObjectDictionary.Objects[0x2100];
        read.LowLimit.Should().BeNullOrEmpty();
        read.SubObjects[0].LowLimit.Should().BeNullOrEmpty("sub-index 0 is not a member");
        read.SubObjects.Where(s => s.Key != 0).Should().OnlyContain(s => s.Value.LowLimit == "1" && s.Value.HighLimit == "0xFF");
    }

    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task A_comparison_finds_no_difference_between_the_compact_form_and_the_expanded_one(string name, bool isConfiguration)
    {
        string text = await TextWithTwoCompact(isConfiguration, more: "LowLimit=1\nHighLimit=0xFF\n");
        (DeviceDocument compact, _) = await OpenText("kept-" + name, text);
        (DeviceDocument opened, _) = await OpenText(name, text);

        ObjectStructure.ExpandCompactObject(opened, 0x2100).Apply();
        DocumentComparison.Compare(compact, opened).Where(e => e.Index == 0x2100).Should().BeEmpty("the model says the same");

        await SaveAndReadBack(opened, name);
        DeviceDocument reopened = await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        DocumentComparison.Compare(compact, reopened).Where(e => e.Index == 0x2100).Should().BeEmpty("and so does the file");
    }

    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task A_limit_taken_over_from_a_compact_object_is_the_one_the_comparison_showed(string name, bool isConfiguration)
    {
        string text = await TextWithTwoCompact(isConfiguration, more: "LowLimit=1\nHighLimit=0xFF\n");
        (DeviceDocument compact, _) = await OpenText("kept-" + name, text);
        (DeviceDocument opened, _) = await OpenText(name, text);
        ObjectStructure.ExpandCompactObject(opened, 0x2100).Apply();
        await SaveAndReadBack(opened, name);
        DeviceDocument target = await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        target.ObjectDictionary.Objects[0x2100].SubObjects[1].LowLimit = "5";

        ComparisonEntry entry = DocumentComparison.Compare(target, compact).Single(e => e.Index == 0x2100);
        entry.SubIndex.Should().Be(1);
        TakeOverChange change = TakeOver.Prepare(target, compact, [entry], _service.GetPendingText);
        target.Trials.Should().Be(1, "a check on another thread must not trust what it read meanwhile");
        change.Taken.Should().ContainSingle();
        change.Apply();

        target.ObjectDictionary.Objects[0x2100].SubObjects[1].LowLimit.Should().Be("1");
        DocumentComparison.Compare(target, compact).Where(e => e.Index == 0x2100).Should().BeEmpty();
    }

    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task A_sub_object_taken_over_from_a_compact_object_arrives_with_the_limits_stated_for_all(string name, bool isConfiguration)
    {
        string text = await TextWithTwoCompact(isConfiguration, more: "LowLimit=1\nHighLimit=0xFF\n");
        (DeviceDocument compact, _) = await OpenText("kept-" + name, text);
        (DeviceDocument opened, _) = await OpenText(name, text);
        ObjectStructure.ExpandCompactObject(opened, 0x2100).Apply();
        await SaveAndReadBack(opened, name);
        DeviceDocument target = await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        CanOpenObject owner = target.ObjectDictionary.Objects[0x2100];
        byte last = owner.SubObjects.Keys.Max();
        ObjectStructure.RemoveSubObject(target, owner, last).Apply();

        ComparisonEntry entry = DocumentComparison.Compare(target, compact).Single(e => e.Index == 0x2100 && e.SubIndex == last);
        TakeOverChange change = TakeOver.Prepare(target, compact, [entry], _service.GetPendingText);
        change.Taken.Should().ContainSingle();
        change.Apply();

        CanOpenSubObject arrived = target.ObjectDictionary.Objects[0x2100].SubObjects[last];
        (arrived.LowLimit, arrived.HighLimit).Should().Be(("1", "0xFF"));
        DocumentComparison.Compare(target, compact).Where(e => e.Index == 0x2100 && e.SubIndex == last).Should().BeEmpty();
    }

    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task The_sub_objects_of_an_expanded_object_can_be_changed(string name, bool isConfiguration)
    {
        (DeviceDocument opened, _) = await OpenText(name, await TextWithTwoCompact(isConfiguration));
        CanOpenObject compact = opened.ObjectDictionary.Objects[0x2100];
        ObjectStructure.CanAddSubObject(opened, compact).Should().BeFalse();
        ObjectStructure.CanRemoveSubObject(compact, 2).Should().BeFalse();
        ObjectAttributes.CanEditObjFlags(compact, 2).Should().BeFalse();
        ObjectAttributes.CanEditDenotation(compact, 0).Should().BeFalse();

        ObjectStructure.ExpandCompactObject(opened, 0x2100).Apply();
        CanOpenObject target = opened.ObjectDictionary.Objects[0x2100];
        ObjectStructure.CanExpandCompactObject(opened, target).Should().BeFalse();
        ObjectAttributes.CanEditObjFlags(target, 2).Should().BeTrue();
        ObjectAttributes.CanEditDenotation(target, 0).Should().BeTrue();
        ObjectStructure.RemoveSubObject(opened, target, 2).Apply();
        ObjectStructure.DuplicateSubObject(opened, target, 1).Apply();
        ObjectStructure.MoveSubObject(opened, target, 3, 9).Apply();
        ObjectStructure.AddSubObject(opened, target, "added", CanOpenDataType.Unsigned32).Apply();
        target.SubObjects[1].ParameterName = "renamed";
        target.SubObjects[1].AccessType = AccessType.ReadOnly;
        string after = await SaveAndReadBack(opened, name);

        after.Should().Contain("renamed").And.Contain("[2100sub9]");

        // The other object is as compact as before.
        CanOpenObject other = opened.ObjectDictionary.Objects[0x2200];
        ObjectStructure.CanAddSubObject(opened, other).Should().BeFalse();
        ObjectStructure.CanRemoveSubObject(other, 1).Should().BeFalse();
        ObjectStructure.CanDuplicateSubObject(opened, other, 1).Should().BeFalse();
        ObjectStructure.CanMoveSubObject(opened, other, 1).Should().BeFalse();
        ObjectAttributes.CanEditObjFlags(other, 1).Should().BeFalse();
        ObjectStructure.CanExpandCompactObject(opened, other).Should().BeTrue();
    }

    // The file breaks a rule here: only an ARRAY or RECORD may be compact. Its elements are kept.
    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task A_compact_VAR_becomes_an_ARRAY_of_single_sections(string name, bool isConfiguration)
    {
        string text = (await TextWithTwoCompact(isConfiguration, more: "HighLimit=0xFF\n"))
            .Replace("ParameterName=Compact\nObjectType=0x8", "ParameterName=Compact\nObjectType=0x7", StringComparison.Ordinal);
        (DeviceDocument opened, _) = await OpenText(name, text);
        CanOpenObject compact = opened.ObjectDictionary.Objects[0x2100];
        compact.ObjectType.Should().Be(CanOpenObjectType.Var);

        StructureChange change = ObjectStructure.ExpandCompactObject(opened, 0x2100);
        change.Apply();
        change.Revert();
        opened.ObjectDictionary.Objects[0x2100].Should().BeSameAs(compact);
        change.Apply();
        string after = await SaveAndReadBack(opened, name);

        SectionLines(after, "2100]").Should().Contain("ObjectType=0x8").And.Contain("SubNumber=5").And.Contain("VendorKey=kept")
            .And.NotContain(l => l.StartsWith("CompactSubObj", StringComparison.Ordinal));
        after.Should().NotContain("[2100Name]");
        DeviceDocument reopened = await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        AssertSame(reopened.ObjectDictionary.Objects[0x2100], opened.ObjectDictionary.Objects[0x2100]);
        reopened.ObjectDictionary.Objects[0x2100].SubObjects[1].ParameterName.Should().Be("first");
        reopened.ObjectDictionary.Objects[0x2100].SubObjects[4].HighLimit.Should().Be("0xFF");
    }

    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task An_expansion_of_a_compact_VAR_undone_after_a_save_is_compact_again(string name, bool isConfiguration)
    {
        string text = (await TextWithTwoCompact(isConfiguration))
            .Replace("ParameterName=Compact\nObjectType=0x8", "ParameterName=Compact\nObjectType=0x7", StringComparison.Ordinal);
        (DeviceDocument opened, _) = await OpenText(name, text);
        StructureChange change = ObjectStructure.ExpandCompactObject(opened, 0x2100);
        change.Apply();
        DeviceDocument saved = await _service.SaveAsync(opened, opened.FilePath!, TestContext.Current.CancellationToken);

        change.Revert();
        string after = await SaveAndReadBack(saved, name);

        SectionLines(after, "2100]").Should().Contain("ObjectType=0x7").And.Contain(l => l.StartsWith("CompactSubObj=", StringComparison.Ordinal));
        after.Should().NotContain("[2100sub");
    }

    [Theory]
    [InlineData("compact.eds", false)]
    [InlineData("compact.dcf", true)]
    public async Task A_compact_VAR_can_be_removed(string name, bool isConfiguration)
    {
        string text = (await TextWithTwoCompact(isConfiguration))
            .Replace("ParameterName=Compact\nObjectType=0x8", "ParameterName=Compact\nObjectType=0x7", StringComparison.Ordinal);
        (DeviceDocument opened, _) = await OpenText(name, text);

        ObjectStructure.RemoveObject(opened, 0x2100).Apply();

        (await SaveAndReadBack(opened, name)).Should().NotContain("[2100");
    }

    // Two changes the library could not write before 1.23, in one save, and another object in the place of the compact one.
    [Theory]
    [InlineData(CanOpenObjectType.Var)]
    [InlineData(CanOpenObjectType.Domain)]
    public async Task A_compact_VAR_can_be_replaced_while_a_DOMAIN_without_an_access_type_changes(byte type)
    {
        string text = (await TextWithTwoCompact(false))
            .Replace("ParameterName=Compact\nObjectType=0x8", "ParameterName=Compact\nObjectType=0x7", StringComparison.Ordinal)
            .Replace("ParameterName=Other\nObjectType=0x8\nDataType=0x0005\nAccessType=ro\nPDOMapping=0\nCompactSubObj=2\n", "ParameterName=Other\nObjectType=0x2\n", StringComparison.Ordinal);
        (DeviceDocument opened, _) = await OpenText("compact.eds", text);
        ObjectStructure.RemoveObject(opened, 0x2100).Apply();
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(0x2100, "Plain", type, CanOpenDataType.Unsigned8)).Apply();
        ObjectRetyping.ChangeObjectType(opened, 0x2200, CanOpenObjectType.Var).Apply();
        opened.ObjectDictionary.Objects[0x2200].AccessType = AccessType.Constant;

        string after = await SaveAndReadBack(opened, "compact.eds");

        after.Should().NotContain("CompactSubObj").And.NotContain("[2100Name]");
        DeviceDocument reopened = await _service.OpenAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        reopened.ObjectDictionary.Objects[0x2100].ObjectType.Should().Be(type);
        reopened.ObjectDictionary.Objects[0x2100].SubObjects.Should().BeEmpty();
        reopened.ObjectDictionary.Objects[0x2200].AccessType.Should().Be(AccessType.Constant);
    }

    // What cannot be written as single sections: members without a data type.
    [Theory]
    [InlineData("ObjectType=0x8\n")]
    [InlineData("ObjectType=0x7\n")]
    public async Task A_compact_object_that_a_save_could_not_write_in_single_sections_is_not_expanded(string keys)
    {
        string text = (await TextWithTwoCompact(false))
            + "\n[2300]\nParameterName=Broken\n" + keys + "PDOMapping=0\nCompactSubObj=2\n";
        (DeviceDocument opened, _) = await OpenText("broken.eds", text.Replace(
            "SupportedObjects=3\n", "SupportedObjects=4\n4=0x2300\n", StringComparison.Ordinal));
        CanOpenObject broken = opened.ObjectDictionary.Objects[0x2300];
        ObjectStructure.IsCompact(broken).Should().BeTrue();

        ObjectStructure.CanExpandCompactObject(opened, broken).Should().BeFalse();
        FluentActions.Invoking(() => ObjectStructure.ExpandCompactObject(opened, 0x2300)).Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("crlf.xdd")]
    [InlineData("crlf.xdc")]
    public async Task An_XML_document_has_no_compact_object_to_expand(string name)
    {
        DeviceDocument document = await _service.OpenAsync(RoundTripCorpus.Get(name).Path, TestContext.Current.CancellationToken);

        document.ObjectDictionary.Objects.Values.Should().NotBeEmpty()
            .And.OnlyContain(o => !ObjectStructure.CanExpandCompactObject(document, o));
    }
}
