using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>
/// Saving an opened file in which <c>ObjFlags</c>, <c>Denotation</c> or the transfer files of an
/// object were changed: those lines change, and nothing else.
/// </summary>
public sealed class SaveAttributesTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 3, 4, 15, 6, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new(new Clock(Now));

    public SaveAttributesTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    public static TheoryData<string> IniNames() => SaveOpenedDocumentTests.IniNames();

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task A_flag_of_an_object_and_of_a_sub_object_adds_one_line_each(string name)
    {
        DeviceDocument opened = await Open(RoundTripCorpus.Get(name).Path);
        string before = opened.SourceText!;
        CanOpenObject identity = opened.ObjectDictionary.Objects[0x1018];
        identity.ObjFlags = ObjectAttributes.With(identity.ObjFlags, ObjectAttributes.RefuseReadOnScan, set: true);
        identity.SubObjects[2].ObjFlags = ObjectAttributes.RefuseWriteOnDownload;

        (List<string> removed, List<string> added) = Differences(before, await Save(opened));

        Body(removed).Should().BeEmpty();
        Body(added).Should().Equal("ObjFlags=0x2", "ObjFlags=0x1");
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task A_flag_set_and_taken_back_saves_the_original_bytes(string name)
    {
        DeviceDocument opened = await Open(RoundTripCorpus.Get(name).Path);
        byte[] before = await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        CanOpenObject setpoint = opened.ObjectDictionary.Objects[0x2000];

        setpoint.ObjFlags = 1;
        setpoint.ObjFlags = 0;
        await Save(opened);

        (await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken)).Should().Equal(before);
    }

    // convert-node.dcf writes ObjFlags=0x1 for 0x1018:01.
    [Theory]
    [InlineData(0x3u, "ObjFlags=0x3")]
    [InlineData(0x80000001u, "ObjFlags=0x80000001")]
    public async Task A_changed_flag_value_replaces_its_line_in_hexadecimal(uint flags, string line)
    {
        DeviceDocument opened = await Open(TestData("convert-node.dcf"));
        string before = opened.SourceText!;
        opened.ObjectDictionary.Objects[0x1018].SubObjects[1].ObjFlags = flags;

        (List<string> removed, List<string> added) = Differences(before, await Save(opened));

        Body(removed).Should().Equal("ObjFlags=0x1");
        Body(added).Should().Equal(line);
    }

    [Fact]
    public async Task Clearing_the_last_flag_removes_the_line()
    {
        DeviceDocument opened = await Open(TestData("convert-node.dcf"));
        string before = opened.SourceText!;
        opened.ObjectDictionary.Objects[0x1018].SubObjects[1].ObjFlags = 0;

        (List<string> removed, List<string> added) = Differences(before, await Save(opened));

        Body(removed).Should().Equal("ObjFlags=0x1");
        Body(added).Should().BeEmpty();
    }

    // The library writes PDOMapping for some object types only; an editor is offered for those.
    [Theory]
    [InlineData("lf.eds", "0x0", true)]
    [InlineData("lf.eds", "0x2", false)]
    [InlineData("lf.eds", "0x5", true)]
    [InlineData("lf.eds", "0x6", false)]
    [InlineData("lf.eds", "0x7", true)]
    [InlineData("lf.eds", "0x8", false)]
    [InlineData("lf.eds", "0x9", false)]
    [InlineData("lf.dcf", "0x2", false)]
    [InlineData("lf.dcf", "0x7", true)]
    public async Task A_changed_pdo_mapping_is_saved_exactly_where_it_can_be_edited(string name, string objectType, bool written)
    {
        string path = Path.Join(_directory, name);
        string added = $"""
            [2100]
            ParameterName=Object
            ObjectType={objectType}
            DataType=0x0007
            AccessType=rw
            PDOMapping=0

            [2200]
            ParameterName=Record
            ObjectType=0x9
            SubNumber=2

            [2200sub0]
            ParameterName=Number of Entries
            ObjectType=0x7
            DataType=0x0005
            AccessType=ro
            DefaultValue=1

            [2200sub1]
            ParameterName=Entry
            ObjectType={objectType}
            DataType=0x0007
            AccessType=rw
            PDOMapping=0

            """;
        string text = (await File.ReadAllTextAsync(RoundTripCorpus.Get(name).Path, TestContext.Current.CancellationToken))
            .Replace("SupportedObjects=1\n1=0x2000\n", "SupportedObjects=3\n1=0x2000\n2=0x2100\n3=0x2200\n", StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, $"{text}\n{added.ReplaceLineEndings("\n")}", TestContext.Current.CancellationToken);
        DeviceDocument opened = await Open(path, copy: false);
        CanOpenObject owner = opened.ObjectDictionary.Objects[0x2100];
        CanOpenObject record = opened.ObjectDictionary.Objects[0x2200];

        ObjectAttributes.CanEditPdoMapping(owner, null).Should().Be(written);
        ObjectAttributes.CanEditPdoMapping(record, 1).Should().Be(written);
        owner.PdoMapping = true;
        record.SubObjects[1].PdoMapping = true;
        await Save(opened);
        DeviceDocument reopened = await Open(path, copy: false);

        reopened.ObjectDictionary.Objects[0x2100].PdoMapping.Should().Be(written);
        reopened.ObjectDictionary.Objects[0x2200].SubObjects[1].PdoMapping.Should().Be(written);
    }

    [Theory]
    [InlineData("lf.dcf")]
    [InlineData("crlf.dcf")]
    public async Task A_denotation_adds_one_line_and_goes_with_it(string name)
    {
        DeviceDocument opened = await Open(RoundTripCorpus.Get(name).Path);
        string before = opened.SourceText!;
        CanOpenObject setpoint = opened.ObjectDictionary.Objects[0x2000];
        CanOpenSubObject vendor = opened.ObjectDictionary.Objects[0x1018].SubObjects[1];
        setpoint.Denotation = "Inlet; valve = 1";
        vendor.Denotation = "Maker";

        string after = await Save(opened);
        (List<string> removed, List<string> added) = Differences(before, after);

        Body(removed).Should().BeEmpty();
        Body(added).Should().Equal("Denotation=Maker", "Denotation=Inlet; valve = 1");

        setpoint.Denotation = null;
        vendor.Denotation = null;
        DeviceDocument reopened = await Open(opened.FilePath!, copy: false);
        reopened.ObjectDictionary.Objects[0x2000].Denotation.Should().Be("Inlet; valve = 1");
        reopened.ObjectDictionary.Objects[0x2000].Denotation = null;
        reopened.ObjectDictionary.Objects[0x1018].SubObjects[1].Denotation = null;
        string removedAgain = await Save(reopened);

        // What is left of both saves is the modification stamp.
        (removed, added) = Differences(before, removedAgain);
        Body(removed).Should().BeEmpty();
        Body(added).Should().BeEmpty();
    }

    // 0x1003 of convert-node.dcf is stored with CompactSubObj.
    [Fact]
    public async Task A_compact_object_takes_a_flag_and_its_sub_object_a_denotation_without_a_section()
    {
        DeviceDocument opened = await Open(TestData("convert-node.dcf"));
        string before = opened.SourceText!;
        CanOpenObject errors = opened.ObjectDictionary.Objects[0x1003];
        errors.ObjFlags = 1;
        errors.SubObjects[1].Denotation = "First";

        string after = await Save(opened);
        (List<string> removed, List<string> added) = Differences(before, after);

        Body(removed).Should().BeEmpty();
        Body(added).Should().BeEquivalentTo("ObjFlags=0x1", "[1003Denotation]", "NrOfEntries=1", "1=First");
        after.Should().NotContain("[1003sub");
    }

    // The reason why the application does not offer the flags of such a sub-object.
    [Fact]
    public async Task A_flag_of_a_compact_sub_object_would_write_a_section_of_its_own()
    {
        DeviceDocument opened = await Open(TestData("convert-node.dcf"));
        CanOpenObject errors = opened.ObjectDictionary.Objects[0x1003];
        errors.SubObjects[1].ObjFlags = 1;

        (await Save(opened)).Should().Contain("[1003sub1]");
        ObjectAttributes.CanEditObjFlags(errors, 1).Should().BeFalse();
    }

    // 0x1F50 of convert-node.dcf is a DOMAIN object with both files.
    [Fact]
    public async Task The_transfer_files_of_a_DOMAIN_object_change_their_lines_and_can_be_removed_and_added()
    {
        DeviceDocument opened = await Open(TestData("convert-node.dcf"));
        string before = opened.SourceText!;
        CanOpenObject program = opened.ObjectDictionary.Objects[0x1F50];
        ObjectAttributes.TakesTransferFiles(program).Should().BeTrue();
        program.UploadFile = "new upload.bin";
        program.DownloadFile = @"C:\firmware\new.bin";

        string changed = await Save(opened);
        (List<string> removed, List<string> added) = Differences(before, changed);
        Body(removed).Should().Equal("UploadFile=up.bin", "DownloadFile=down.bin");
        Body(added).Should().Equal("UploadFile=new upload.bin", @"DownloadFile=C:\firmware\new.bin");

        DeviceDocument reopened = await Open(opened.FilePath!, copy: false);
        reopened.ObjectDictionary.Objects[0x1F50].UploadFile = null;
        reopened.ObjectDictionary.Objects[0x1F50].DownloadFile = null;
        string without = await Save(reopened);
        (removed, added) = Differences(changed, without);
        Body(removed).Should().Equal("UploadFile=new upload.bin", @"DownloadFile=C:\firmware\new.bin");
        Body(added).Should().BeEmpty();

        DeviceDocument bare = await Open(opened.FilePath!, copy: false);
        bare.ObjectDictionary.Objects[0x1F50].UploadFile = "up.bin";
        (removed, added) = Differences(without, await Save(bare));
        Body(removed).Should().BeEmpty();
        Body(added).Should().Equal("UploadFile=up.bin");
    }

    private static string TestData(string name) => Path.Join(AppContext.BaseDirectory, "TestData", name);

    private async Task<DeviceDocument> Open(string source, bool copy = true)
    {
        string path = copy ? Path.Join(_directory, Path.GetFileName(source)) : source;
        if (copy)
        {
            File.Copy(source, path);
        }

        return await _service.OpenAsync(path, TestContext.Current.CancellationToken);
    }

    private async Task<string> Save(DeviceDocument document)
        => (await _service.SaveAsync(document, document.FilePath!, TestContext.Current.CancellationToken)).SourceText!;

    private static (List<string> Removed, List<string> Added) Differences(string before, string after)
        => SaveStructureTests.Differences(before, after);

    // Without the empty lines and the modification stamp.
    private static List<string> Body(List<string> lines)
        => [.. lines.Select(l => l.TrimEnd()).Where(l => l.Length > 0 && !l.StartsWith("Modifi", StringComparison.Ordinal))];

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
