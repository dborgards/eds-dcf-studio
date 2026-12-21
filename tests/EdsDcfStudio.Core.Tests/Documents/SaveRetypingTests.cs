using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>Saving an opened file in which an object got another object type or data type: that object's lines change, and nothing else.</summary>
public sealed class SaveRetypingTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 3, 4, 15, 6, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new(new Clock(Now));

    public SaveRetypingTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    public static TheoryData<string> IniNames() => SaveOpenedDocumentTests.IniNames();

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task Another_data_type_of_a_VAR_changes_its_DataType_line_only(string name)
    {
        DeviceDocument opened = await Open(name);
        string before = opened.SourceText!;
        ObjectRetyping.ChangeDataType(opened, 0x2000, null, CanOpenDataType.Integer32).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        Body(removed).Should().Equal("DataType=0x0003");
        Body(added).Should().Equal("DataType=0x4");
        opened.ObjectDictionary.Objects[0x2000].LowLimit.Should().Be("-1000");
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task Values_the_new_data_type_does_not_take_lose_their_lines(string name)
    {
        DeviceDocument opened = await Open(name);
        string before = opened.SourceText!;
        ObjectRetyping.ChangeDataType(opened, 0x2000, null, CanOpenDataType.Unsigned8).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        Body(removed).Should().BeEquivalentTo("DataType=0x0003", "LowLimit=-1000", "HighLimit=1000");
        Body(added).Should().Equal("DataType=0x5");
    }

    [Theory]
    [InlineData("lf.dcf")]
    [InlineData("crlf.dcf")]
    public async Task A_configured_value_the_new_data_type_does_not_take_loses_its_line(string name)
    {
        DeviceDocument opened = await Open(name);
        string before = opened.SourceText!;
        ObjectRetyping.ChangeDataType(opened, 0x1017, null, CanOpenDataType.Unsigned8).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        Body(removed).Should().BeEquivalentTo("DataType=0x0006", "ParameterValue=500");
        Body(added).Should().Equal("DataType=0x5");
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task Another_data_type_of_a_sub_object_changes_its_DataType_line_only(string name)
    {
        DeviceDocument opened = await Open(name);
        string before = opened.SourceText!;
        ObjectRetyping.ChangeDataType(opened, 0x1018, 2, CanOpenDataType.Integer32).Apply();

        (List<string> removed, List<string> added) = Differences(before, await SaveAndReadBack(opened, name));

        Body(removed).Should().Equal("DataType=0x0007");
        Body(added).Should().Equal("DataType=0x4");
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task RECORD_to_ARRAY_and_back_changes_the_ObjectType_line_only(string name)
    {
        DeviceDocument opened = await Open(name);
        string before = opened.SourceText!;
        ObjectRetyping.ChangeObjectType(opened, 0x1018, CanOpenObjectType.Array).Apply();

        string asArray = await SaveAndReadBack(opened, name);
        (List<string> removed, List<string> added) = Differences(before, asArray);

        Body(removed).Should().Equal("ObjectType=0x9");
        Body(added).Should().Equal("ObjectType=0x8");

        DeviceDocument reopened = await _service.OpenAsync(Path.Join(_directory, name), TestContext.Current.CancellationToken);
        ObjectRetyping.ChangeObjectType(reopened, 0x1018, CanOpenObjectType.Record).Apply();
        (removed, added) = Differences(asArray, await SaveAndReadBack(reopened, name));

        Body(removed).Should().Equal("ObjectType=0x8");
        Body(added).Should().Equal("ObjectType=0x9");
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task VAR_to_ARRAY_and_back_by_revert_gives_the_original_bytes(string name)
    {
        DeviceDocument opened = await Open(name);
        string path = opened.FilePath!;
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        StructureChange change = ObjectRetyping.ChangeObjectType(opened, 0x2000, CanOpenObjectType.Array);
        change.Apply();
        change.Revert();

        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
    }

    // The same after the ARRAY was written: the revert meets a file that has the sub-object sections.
    // The VAR says what it said; lines written anew are spelled as the library spells them.
    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task A_revert_after_a_save_restores_the_lines_of_the_VAR(string name)
    {
        DeviceDocument opened = await Open(name);
        CanOpenObject original = opened.ObjectDictionary.Objects[0x2000];
        StructureChange change = ObjectRetyping.ChangeObjectType(opened, 0x2000, CanOpenObjectType.Array);
        change.Apply();
        DeviceDocument saved = await _service.SaveAsync(opened, opened.FilePath!, TestContext.Current.CancellationToken);
        saved.SourceText.Should().Contain("[2000sub1]");

        // The history of the application reverts on the document it has after the save, which holds the same model.
        change.Revert();
        string after = await SaveAndReadBack(saved, name);

        after.Should().NotContain("[2000sub");
        CanOpenObject read = (await _service.OpenAsync(Path.Join(_directory, name), TestContext.Current.CancellationToken))
            .ObjectDictionary.Objects[0x2000];
        read.Should().BeEquivalentTo(original);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task VAR_to_RECORD_is_read_back_as_the_model_says(string name)
    {
        DeviceDocument opened = await Open(name);
        ObjectRetyping.ChangeObjectType(opened, 0x2000, CanOpenObjectType.Record).Apply();

        await SaveAndReadBack(opened, name);

        DeviceDocument reopened = await _service.OpenAsync(Path.Join(_directory, name), TestContext.Current.CancellationToken);
        CanOpenObject record = reopened.ObjectDictionary.Objects[0x2000];
        record.ObjectType.Should().Be(CanOpenObjectType.Record);
        record.SubNumber.Should().Be(2);
        record.DataType.Should().BeNull();
        record.DefaultValue.Should().BeNullOrEmpty();
        record.LowLimit.Should().BeNullOrEmpty();
        record.PdoMapping.Should().BeFalse();
        record.SubObjects.Keys.Should().Equal((byte)0, (byte)1);
        record.SubObjects[0].DefaultValue.Should().Be("1");
        CanOpenSubObject element = record.SubObjects[1];
        element.ParameterName.Should().Be("Valve Setpoint");
        element.DataType.Should().Be(CanOpenDataType.Integer16);
        element.AccessType.Should().Be(AccessType.ReadWriteOutput);
        element.DefaultValue.Should().Be("0");
        element.LowLimit.Should().Be("-1000");
        element.HighLimit.Should().Be("1000");
        element.PdoMapping.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task ARRAY_to_VAR_takes_the_sub_object_sections_away(string name)
    {
        DeviceDocument opened = await Open(name);
        ObjectRetyping.ChangeObjectType(opened, 0x2000, CanOpenObjectType.Array).Apply();
        await SaveAndReadBack(opened, name);
        DeviceDocument array = await _service.OpenAsync(Path.Join(_directory, name), TestContext.Current.CancellationToken);
        ObjectRetyping.ChangeObjectType(array, 0x2000, CanOpenObjectType.Var).Apply();

        string after = await SaveAndReadBack(array, name);

        after.Should().NotContain("[2000sub");
        DeviceDocument reopened = await _service.OpenAsync(Path.Join(_directory, name), TestContext.Current.CancellationToken);
        CanOpenObject variable = reopened.ObjectDictionary.Objects[0x2000];
        variable.ObjectType.Should().Be(CanOpenObjectType.Var);
        variable.SubNumber.Should().BeNull();
        variable.DataType.Should().Be(CanOpenDataType.Integer16);
        variable.LowLimit.Should().Be("-1000");
        variable.PdoMapping.Should().BeTrue();
    }

    [Theory]
    [InlineData("lf.dcf")]
    [InlineData("crlf.dcf")]
    public async Task A_configured_value_goes_with_the_element_and_back(string name)
    {
        DeviceDocument opened = await Open(name);
        ObjectRetyping.ChangeObjectType(opened, 0x1017, CanOpenObjectType.Array).Apply();
        await SaveAndReadBack(opened, name);

        DeviceDocument array = await _service.OpenAsync(Path.Join(_directory, name), TestContext.Current.CancellationToken);
        array.ObjectDictionary.Objects[0x1017].ParameterValue.Should().BeNullOrEmpty();
        array.ObjectDictionary.Objects[0x1017].SubObjects[1].ParameterValue.Should().Be("500");
        ObjectRetyping.ChangeObjectType(array, 0x1017, CanOpenObjectType.Var).Apply();
        await SaveAndReadBack(array, name);

        (await _service.OpenAsync(Path.Join(_directory, name), TestContext.Current.CancellationToken))
            .ObjectDictionary.Objects[0x1017].ParameterValue.Should().Be("500");
    }

    // The lines that are not the stamp of the save and not empty, without the spaces one test file has around "=".
    private static List<string> Body(List<string> lines)
        => [.. lines.Where(l => l.Length > 0 && !l.StartsWith("Modification", StringComparison.Ordinal))
            .Select(l => l.Replace(" ", string.Empty, StringComparison.Ordinal).TrimEnd())];

    private async Task<DeviceDocument> Open(string name)
    {
        string path = Path.Join(_directory, name);
        File.Copy(RoundTripCorpus.Get(name).Path, path);
        return await _service.OpenAsync(path, TestContext.Current.CancellationToken);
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

    private static string Canonical(DeviceDocument document)
        => document.DataSheet is { } sheet
            ? CanOpenFile.Eds.WriteToString(sheet)
            : CanOpenFile.Dcf.WriteToString(document.Configuration!);

    private IEnumerable<string> Findings(DeviceDocument document) => _service.Validate(document).Select(i => i.ToString()!);

    private static (List<string> Removed, List<string> Added) Differences(string before, string after)
        => SaveStructureTests.Differences(before, after);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
