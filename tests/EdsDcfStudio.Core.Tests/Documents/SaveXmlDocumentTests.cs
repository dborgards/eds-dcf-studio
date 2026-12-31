using System.Text;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>
/// Opened XDD and XDC files are saved through the library's <c>UpdateString</c>: an unchanged file
/// stays byte for byte, a change alters the lines that carry it, and what a save cannot write is
/// refused instead of lost.
/// </summary>
public sealed class SaveXmlDocumentTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 3, 4, 15, 6, 0, TimeSpan.Zero);
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new(new FixedTime(Now));

    public SaveXmlDocumentTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> XmlNames()
    {
        var data = new TheoryData<string>();
        foreach (CorpusFile file in RoundTripCorpus.All.Where(f => f.IsXml))
        {
            data.Add(file.Name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(XmlNames))]
    public async Task An_unchanged_file_is_saved_byte_for_byte(string name)
    {
        string path = Copy(name);
        byte[] before = await File.ReadAllBytesAsync(path, Token);
        DeviceDocument opened = await _service.OpenAsync(path, Token);

        await _service.SaveAsync(opened, path, Token);

        (await File.ReadAllBytesAsync(path, Token)).Should().Equal(before);
        Directory.GetFiles(_directory).Should().Equal([path], "no backup and no temporary file");
    }

    [Theory]
    [MemberData(nameof(XmlNames))]
    public async Task One_changed_value_changes_its_line_and_the_two_profile_bodies(string name)
    {
        CorpusFile corpus = RoundTripCorpus.Get(name);
        string path = Copy(name);
        byte[] before = await File.ReadAllBytesAsync(path, Token);
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = "Renamed device type";

        await _service.SaveAsync(opened, path, Token);

        byte[] after = await File.ReadAllBytesAsync(path, Token);
        after.Take(corpus.Bom.Length).Should().Equal(corpus.Bom);
        string[] old = Lines(corpus.TextEncoding.GetString(before.AsSpan(corpus.Bom.Length)));
        string[] updated = Lines(corpus.TextEncoding.GetString(after.AsSpan(corpus.Bom.Length)));
        updated.Should().HaveCount(old.Length);
        string[] changed = [.. updated.Where((line, i) => line != old[i])];
        changed.Should().HaveCount(3);
        changed.Count(l => l.Contains("fileModificationDate=\"2027-03-04\"", StringComparison.Ordinal)
            && l.Contains("fileModificationTime=\"15:06:00\"", StringComparison.Ordinal)).Should().Be(2);
        changed.Should().ContainSingle(l => l.Contains("name=\"Renamed device type\"", StringComparison.Ordinal));
        File.ReadAllBytes(path + ".bak").Should().Equal(before);

        DeviceDocument reopened = await _service.OpenAsync(path, Token);
        reopened.ObjectDictionary.Objects[0x1000].ParameterName.Should().Be("Renamed device type");
    }

    [Theory]
    [InlineData("utf-16", false, true)]
    [InlineData("utf-16", true, true)]
    [InlineData("utf-16", false, false)]
    [InlineData("utf-16", true, false)]
    [InlineData("iso-8859-1", false, false)]
    [InlineData("windows-1252", false, false)]
    [InlineData("utf-8", false, true)]
    public async Task The_declared_encoding_and_the_mark_are_kept(string declared, bool bigEndian, bool mark)
    {
        Encoding encoding = declared switch
        {
            "utf-16" => new UnicodeEncoding(bigEndian, mark),
            "iso-8859-1" => Encoding.Latin1,
            "windows-1252" => CodePagesEncodingProvider.Instance.GetEncoding(1252)!,
            _ => new UTF8Encoding(mark),
        };
        string text = (await File.ReadAllTextAsync(RoundTripCorpus.Get("lf.xdd").Path, Token))
            .Replace("encoding=\"utf-8\"", $"encoding=\"{declared}\"", StringComparison.Ordinal)
            .Replace("Example Vendor", "Ex\u00E4mple Vendor", StringComparison.Ordinal);
        string path = Path.Join(_directory, "encoded.xdd");
        byte[] before = [.. mark ? encoding.GetPreamble() : [], .. encoding.GetBytes(text)];
        await File.WriteAllBytesAsync(path, before, Token);
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        opened.DeviceInfo.VendorName.Should().Be("Ex\u00E4mple Vendor");
        opened.SourceText.Should().Be(text);

        DeviceDocument saved = await _service.SaveAsync(opened, path, Token);
        (await File.ReadAllBytesAsync(path, Token)).Should().Equal(before);

        saved.DeviceInfo.VendorName = "\u00D6ther";
        await _service.SaveAsync(saved, path, Token);

        byte[] after = await File.ReadAllBytesAsync(path, Token);
        byte[] preamble = mark ? encoding.GetPreamble() : [];
        after.Take(preamble.Length).Should().Equal(preamble);
        encoding.GetString(after.AsSpan(preamble.Length)).Should().StartWith($"<?xml version=\"1.0\" encoding=\"{declared}\"?>")
            .And.Contain("\u00D6ther");
        (await _service.OpenAsync(path, Token)).DeviceInfo.VendorName.Should().Be("\u00D6ther");
    }

    [Fact]
    public async Task Bytes_that_do_not_fit_the_declared_encoding_are_refused()
    {
        byte[] bytes = await File.ReadAllBytesAsync(RoundTripCorpus.Get("lf.xdd").Path, Token);
        bytes[Encoding.ASCII.GetString(bytes).IndexOf("Example", StringComparison.Ordinal)] = 0xE4;
        string path = Path.Join(_directory, "bad.xdd");
        await File.WriteAllBytesAsync(path, bytes, Token);

        Func<Task> open = () => _service.OpenAsync(path, Token);

        (await open.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.Malformed);
    }

    [Fact]
    public async Task A_character_the_encoding_cannot_hold_writes_nothing()
    {
        string path = Copy("latin1.xdd");
        byte[] before = await File.ReadAllBytesAsync(path, Token);
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        opened.DeviceInfo.VendorName = "\u4E2D";

        Func<Task> save = () => _service.SaveAsync(opened, path, Token);

        (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.UnencodableText);
        (await File.ReadAllBytesAsync(path, Token)).Should().Equal(before);
    }

    public static TheoryData<string, string> Edits()
    {
        var data = new TheoryData<string, string>();
        foreach (string file in new[] { "sample.xdd", "sample.xdc", "profile.xdd" })
        {
            foreach (string edit in Changes.Keys)
            {
                bool configuration = file.EndsWith(".xdc", StringComparison.Ordinal);
                if (configuration || !ConfigurationOnly.Contains(edit))
                {
                    data.Add(file, edit);
                }
            }
        }

        return data;
    }

    private static readonly string[] ConfigurationOnly =
        ["value", "value of a sub-object", "denotation", "denotation of sub-index 0", "node-ID", "node name", "network name", "net number", "bit rate", "manager"];

    // Every change the application offers for an XDD or XDC (see EditRules), as the editors make it.
    private static readonly Dictionary<string, Action<DeviceDocument>> Changes = new()
    {
        ["name"] = d => Object(d, 0x1017).ParameterName = "Heartbeat <&\"'>",
        ["default value"] = d => Object(d, 0x1017).DefaultValue = "100",
        ["no default value"] = d => Object(d, 0x1017).DefaultValue = null,
        ["limits"] = d => (Object(d, 0x1017).LowLimit, Object(d, 0x1017).HighLimit) = ("1", "200"),
        ["read only"] = d => Object(d, 0x1017).AccessType = AccessType.ReadOnly,
        ["write only"] = d => Object(d, 0x1017).AccessType = AccessType.WriteOnly,
        ["constant"] = d => Object(d, 0x1017).AccessType = AccessType.Constant,
        ["pdo mapping on"] = d => Object(d, 0x1017).PdoMapping = true,
        ["pdo mapping off"] = d => Object(d, 0x1001).PdoMapping = false,
        ["flags"] = d => Object(d, 0x1017).ObjFlags = 3,
        ["flags of a record"] = d => Object(d, 0x1018).ObjFlags = 1,
        ["flags of a sub-object"] = d => Object(d, 0x1018).SubObjects[1].ObjFlags = 2,
        ["value"] = d => Object(d, 0x1017).ParameterValue = "42",
        ["value of a sub-object"] = d => Object(d, 0x1018).SubObjects[1].ParameterValue = "0x2",
        ["denotation"] = d => Object(d, 0x1017).Denotation = "Beat",
        ["denotation of sub-index 0"] = d => Object(d, 0x1018).SubObjects[0].Denotation = "Count",
        ["file version"] = d => (d.FileInfo.FileVersion, d.FileInfo.FileVersionText) = (7, null),
        ["created by"] = d => d.FileInfo.CreatedBy = "Somebody",
        ["modified by"] = d => d.FileInfo.ModifiedBy = "Somebody else",
        ["product name"] = d => d.DeviceInfo.ProductName = "Another product",
        ["vendor name"] = d => d.DeviceInfo.VendorName = "Another vendor",
        ["order code"] = d => Rules(d).ChangeOrderCode(d.DeviceInfo, "OC-2").Apply(),
        ["no order code"] = d => Rules(d).ChangeOrderCode(d.DeviceInfo, string.Empty).Apply(),
        ["revision number"] = d => Rules(d).ChangeRevisionNumber(d.DeviceInfo, 7).Apply(),
        ["vendor number"] = d => d.DeviceInfo.VendorNumber = 0x1AB,
        ["product number"] = d => d.DeviceInfo.ProductNumber = 0x1AC,
        ["granularity"] = d => d.DeviceInfo.Granularity = 16,
        ["dynamic channels"] = d => d.DeviceInfo.DynamicChannelsSupported = 4,
        ["receive PDOs"] = d => d.DeviceInfo.NrOfRxPdo = 4,
        ["transmit PDOs"] = d => d.DeviceInfo.NrOfTxPdo = 4,
        ["bit rate 10"] = d => d.DeviceInfo.SupportedBaudRates.BaudRate10 ^= true,
        ["bit rate 250"] = d => d.DeviceInfo.SupportedBaudRates.BaudRate250 ^= true,
        ["boot up master"] = d => d.DeviceInfo.SimpleBootUpMaster ^= true,
        ["boot up slave"] = d => d.DeviceInfo.SimpleBootUpSlave ^= true,
        ["group messaging"] = d => d.DeviceInfo.GroupMessaging ^= true,
        ["LSS"] = d => d.DeviceInfo.LssSupported ^= true,
        ["node-ID"] = d => d.Commissioning!.NodeId = 9,
        ["node name"] = d => d.Commissioning!.NodeName = "Node nine",
        ["network name"] = d => d.Commissioning!.NetworkName = "Another network",
        ["net number"] = d => d.Commissioning!.NetNumber = 7,
        ["bit rate"] = d => d.Commissioning!.Baudrate = 500,
        ["manager"] = d => d.Commissioning!.CANopenManager ^= true,
        ["add a variable"] = d => ObjectStructure.AddObject(d, ObjectStructure.CreateObject(0x2100, "New", CanOpenObjectType.Var, CanOpenDataType.Unsigned16)).Apply(),
        ["add a record"] = d => ObjectStructure.AddObject(d, ObjectStructure.CreateObject(0x2101, "New record", CanOpenObjectType.Record, 0)).Apply(),
        ["add an array and an element"] = d =>
        {
            ObjectStructure.AddObject(d, ObjectStructure.CreateObject(0x2102, "New array", CanOpenObjectType.Array, 0)).Apply();
            ObjectStructure.AddSubObject(d, Object(d, 0x2102), "First", CanOpenDataType.Unsigned8).Apply();
        },
        ["remove an object"] = d => ObjectStructure.RemoveObject(d, 0x1017).Apply(),
        ["move an object"] = d => ObjectStructure.MoveObject(d, 0x1017, 0x2200).Apply(),
        ["duplicate an object"] = d => ObjectStructure.AddObject(d, ObjectCopy.To(Object(d, 0x1018), 0x2201)).Apply(),
        ["add a sub-object"] = d => ObjectStructure.AddSubObject(d, Object(d, 0x1018), "Extra", CanOpenDataType.Unsigned32).Apply(),
        ["remove a sub-object"] = d => ObjectStructure.RemoveSubObject(d, Object(d, 0x1018), 2).Apply(),
        ["move a sub-object"] = d => ObjectStructure.MoveSubObject(d, Object(d, 0x1018), 2, 5).Apply(),
        ["duplicate a sub-object"] = d => ObjectStructure.DuplicateSubObject(d, Object(d, 0x1018), 2).Apply(),
        ["another data type"] = d => ObjectRetyping.ChangeDataType(d, 0x1017, null, CanOpenDataType.Unsigned32).Apply(),
        ["variable to array"] = d => ObjectRetyping.ChangeObjectType(d, 0x1017, CanOpenObjectType.Array).Apply(),
        ["variable to record and back"] = d =>
        {
            ObjectRetyping.ChangeObjectType(d, 0x1017, CanOpenObjectType.Record).Apply();
            ObjectRetyping.ChangeObjectType(d, 0x1017, CanOpenObjectType.Var).Apply();
        },
    };

    [Theory]
    [MemberData(nameof(Edits))]
    public async Task A_change_is_in_the_file_that_is_read_again(string file, string edit)
    {
        DeviceDocument opened = await _service.OpenAsync(await XmlFileAsync(file), Token);
        Changes[edit](opened);

        DeviceDocument saved = await _service.SaveAsync(opened, opened.FilePath!, Token);

        DeviceDocument reopened = await _service.OpenAsync(saved.FilePath!, Token);
        Differences(opened, reopened).Should().BeEmpty();
    }

    // convert-device.xdd has two order numbers and a hardware and a software version, but no firmware version.
    [Fact]
    public async Task The_order_code_and_the_revision_number_leave_the_other_entries_alone()
    {
        string path = await XmlFileAsync("profile.xdd");
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        (Action Apply, Action Revert) code = Rules(opened).ChangeOrderCode(opened.DeviceInfo, "OC-2");
        (Action Apply, Action Revert) revision = Rules(opened).ChangeRevisionNumber(opened.DeviceInfo, 7);
        code.Apply();
        revision.Apply();

        DeviceDocument saved = await _service.SaveAsync(opened, path, Token);

        string after = await File.ReadAllTextAsync(path, Token);
        after.Should().Contain("<co:orderNumber>OC-2</co:orderNumber><co:orderNumber>SVC-101</co:orderNumber>");
        after.Should().Contain("versionType=\"HW\">B2<").And.Contain("versionType=\"SW\">1.4.0<").And.Contain(">7</co:version>");
        CanOpenFile.Xdd.ReadString(CanOpenFile.Xdd.WriteToString(saved.DataSheet!)).DeviceInfo.OrderCode
            .Should().Be("OC-2", "a conversion writes the model anew");

        // Undone after the save, and saved once more.
        code.Revert();
        revision.Revert();
        await _service.SaveAsync(saved, path, Token);
        DeviceDocument reopened = await _service.OpenAsync(path, Token);
        Differences(await _service.OpenAsync(TestFiles.PathOf("convert-device.xdd"), Token), reopened)
            .Should().OnlyContain(d => d.Contains("Modification", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("<co:version versionType=\"FW\">5</co:version>", true)]
    [InlineData("<co:version versionType=\"FW\">V1.04</co:version>", false)]
    [InlineData("<co:version versionType=\"FW\">5</co:version><co:version versionType=\"FW\">6</co:version>", false)]
    public async Task The_revision_number_is_offered_where_a_save_writes_it(string versions, bool offered)
    {
        string text = await File.ReadAllTextAsync(RoundTripCorpus.Get("lf.xdd").Path, Token);
        const string Version = "<co:version versionType=\"FW\">65538</co:version>";
        text.Should().Contain(Version);
        string path = Path.Join(_directory, "versions.xdd");
        await File.WriteAllTextAsync(path, text.Replace(Version, versions, StringComparison.Ordinal), Token);
        DeviceDocument opened = await _service.OpenAsync(path, Token);

        Rules(opened).KeepsRevisionNumber(opened.DeviceInfo).Should().Be(offered);
        if (offered)
        {
            Rules(opened).ChangeRevisionNumber(opened.DeviceInfo, 7).Apply();
            _service.GetPendingText(opened).Text.Should().Contain(">7</co:version>");
        }
    }

    [Fact]
    public async Task A_change_of_the_PDO_mapping_is_in_the_file_that_is_read_again()
    {
        DeviceDocument opened = await _service.OpenAsync(await XmlFileAsync("drive.xdd", "pdo-drive.eds"), Token);
        Pdo pdo = PdoReader.Read(opened).First(p => p.Entries.Count > 0 && PdoMapping.WhyFixed(opened, p) == PdoMappingRefusal.None);
        PdoMapping.Remove(opened, pdo, pdo.Entries[0].SubIndex).Apply();

        DeviceDocument saved = await _service.SaveAsync(opened, opened.FilePath!, Token);

        Differences(opened, await _service.OpenAsync(saved.FilePath!, Token)).Should().BeEmpty();
    }

    // What EditRules withholds, and what the editors cannot foresee: each would be left out of the
    // file by EdsDcfNet without an error. A test of this table that stops throwing says the
    // library has learnt it.
    private static readonly Dictionary<string, Action<DeviceDocument>> Unwritable = new()
    {
        ["file revision"] = d => d.FileInfo.FileRevision = 9,
        ["description"] = d => d.FileInfo.Description = "About it",
        ["upload file"] = d => Object(d, 0x1017).UploadFile = "a.bin",
        ["rww"] = d => Object(d, 0x1017).AccessType = AccessType.ReadWriteOutput,
    };

    public static TheoryData<string> UnwritableNames() => [.. Unwritable.Keys];

    [Theory]
    [MemberData(nameof(UnwritableNames))]
    public async Task What_the_library_would_leave_out_fails_the_save_and_leaves_the_file(string edit)
    {
        string path = await XmlFileAsync("sample.xdc");
        byte[] before = await File.ReadAllBytesAsync(path, Token);
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        Unwritable[edit](opened);

        _service.GetPendingText(opened).Error.Should().Be(DeviceDocumentError.Unwritable);
        Func<Task> save = () => _service.SaveAsync(opened, path, Token);

        (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.Unwritable);
        (await File.ReadAllBytesAsync(path, Token)).Should().Equal(before);
        Directory.GetFiles(_directory).Should().Equal([path]);
    }

    [Fact]
    public async Task A_default_value_that_comes_from_the_application_process_cannot_be_removed()
    {
        string path = Path.Join(_directory, "convert-device.xdd");
        File.Copy(TestFiles.PathOf("convert-device.xdd"), path);
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        Object(opened, 0x2000).DefaultValue.Should().Be("5");
        Object(opened, 0x2000).DefaultValue = null;

        Func<Task> save = () => _service.SaveAsync(opened, path, Token);

        (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.Unwritable);
    }

    [Fact]
    public async Task A_new_device_saved_as_XDD_can_be_changed_and_saved_again()
    {
        DeviceDocument created = _service.CreateFromTemplate(
            Core.Templates.DeviceTemplates.Generic, new Core.Templates.NewDeviceOptions("Vendor", "Product", "Code"));
        string path = Path.Join(_directory, "new.xdd");
        DeviceDocument saved = await _service.SaveAsync(created, path, Token);
        byte[] first = await File.ReadAllBytesAsync(path, Token);

        saved = await _service.SaveAsync(saved, path, Token);
        (await File.ReadAllBytesAsync(path, Token)).Should().Equal(first);

        saved.DeviceInfo.ProductName = "Another product";
        Rules(saved).ChangeOrderCode(saved.DeviceInfo, "Another code").Apply();
        Rules(saved).ChangeRevisionNumber(saved.DeviceInfo, 7).Apply();
        await _service.SaveAsync(saved, path, Token);

        DeviceInfo info = (await _service.OpenAsync(path, Token)).DeviceInfo;
        (info.ProductName, info.OrderCode, info.RevisionNumber).Should().Be(("Another product", "Another code", 7u));
    }

    // XML has no word for "rww", so the file says "rw". That is no change a later save has to
    // write; one made afterwards is, and is refused instead of lost.
    [Fact]
    public async Task What_a_new_XDD_cannot_say_does_not_stop_the_next_save()
    {
        DeviceDocument created = _service.CreateFromTemplate(
            Core.Templates.DeviceTemplates.All.Single(t => t.Id == "cia401"), new Core.Templates.NewDeviceOptions("Vendor", "Product", "Code"));
        CanOpenObject record = created.ObjectDictionary.Objects[created.ObjectDictionary.OptionalObjects.First(i => i >= 0x6000)];
        CanOpenSubObject output = record.SubObjects[1];
        output.AccessType = AccessType.ReadWriteOutput;
        string path = Path.Join(_directory, "new.xdd");
        DeviceDocument saved = await _service.SaveAsync(created, path, Token);

        saved.DeviceInfo.ProductName = "Another product";
        saved = await _service.SaveAsync(saved, path, Token);

        output.AccessType.Should().Be(AccessType.ReadWriteOutput);
        (await _service.OpenAsync(path, Token)).DeviceInfo.ProductName.Should().Be("Another product");

        output.AccessType = AccessType.ReadWriteInput;
        Func<Task> save = () => _service.SaveAsync(saved, path, Token);
        await save.Should().ThrowAsync<DeviceDocumentException>();
        output.AccessType.Should().Be(AccessType.ReadWriteInput);
    }

    // The document stays editable while its first file is written. What is changed meanwhile is
    // no part of what the format cannot say, whether the file caught it or not.
    [Fact]
    public async Task A_change_made_while_a_new_XDD_is_written_does_not_pass_as_something_the_format_cannot_say()
    {
        DeviceDocument created = _service.CreateFromTemplate(
            Core.Templates.DeviceTemplates.Generic, new Core.Templates.NewDeviceOptions("Vendor", "Product", "Code"));
        string path = Path.Join(_directory, "new.xdd");

        Task<DeviceDocument> saving = _service.SaveAsync(created, path, Token);
        created.DeviceInfo.OrderCode = "Changed meanwhile";
        DeviceDocument saved = await saving;

        saved.NotCarried.Should().NotContain(d => d.Contains("OrderCode", StringComparison.Ordinal));
    }

    [Fact]
    public void Other_entries_of_a_list_are_another_difference_than_the_ones_before()
    {
        var read = new { Items = new[] { "a" } };

        IReadOnlySet<string> before = XmlSaveCheck.Differences(new { Items = new[] { "a", "b" } }, read);
        IReadOnlySet<string> after = XmlSaveCheck.Differences(new { Items = new[] { "a", "c" } }, read);

        before.Should().ContainSingle();
        after.Except(before).Should().ContainSingle("the same number of other entries is not what was accepted");
    }

    private static EditRules Rules(DeviceDocument document) => EditRules.For(document.Format);

    private static CanOpenObject Object(DeviceDocument document, ushort index) => document.ObjectDictionary.Objects[index];

    private static IReadOnlyList<string> Differences(DeviceDocument first, DeviceDocument second)
        => [.. ModelDifferences.Between(
            (object?)first.DataSheet ?? first.Configuration!,
            (object?)second.DataSheet ?? second.Configuration!).Select(d => d.Path)];

    // A file of the library's own writing from a synthetic fixture, or the hand-made XDD with an
    // ApplicationProcess and vendor attributes.
    private async Task<string> XmlFileAsync(string name, string? from = null)
    {
        string path = Path.Join(_directory, name);
        if (name == "profile.xdd")
        {
            File.Copy(TestFiles.PathOf("convert-device.xdd"), path);
        }
        else if (name.EndsWith(".xdc", StringComparison.Ordinal))
        {
            DeviceDocument source = await _service.OpenAsync(TestFiles.PathOf("sample-node.dcf"), Token);
            await File.WriteAllTextAsync(path, CanOpenFile.Xdc.WriteToString(source.Configuration!), Token);
        }
        else
        {
            DeviceDocument source = await _service.OpenAsync(TestFiles.PathOf(from ?? "sample-device.eds"), Token);
            await File.WriteAllTextAsync(path, CanOpenFile.Xdd.WriteToString(source.DataSheet!), Token);
        }

        return path;
    }

    private string Copy(string name)
    {
        string path = Path.Join(_directory, name);
        File.Copy(RoundTripCorpus.Get(name).Path, path);
        return path;
    }

    private static string[] Lines(string text) => text.Split('\n');

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
