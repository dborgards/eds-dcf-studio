using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>
/// A changed <c>[DeviceComissioning]</c> changes its own lines and the modification date and time,
/// and nothing else: how <c>Dcf.UpdateString</c> treats the section.
/// </summary>
public sealed class SaveCommissioningTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new(new FixedTime(new DateTimeOffset(2027, 3, 4, 15, 6, 0, TimeSpan.Zero)));

    public SaveCommissioningTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly string[] Stamp = ["ModificationTime=03:06PM", "ModificationDate=03-04-2027"];

    // Changes the model of the opened file, saves it and returns its lines before and after.
    private async Task<(List<string> Removed, List<string> Added, string[] After)> SaveAsync(string text, Action<DeviceConfigurationFile> change)
    {
        string path = Path.Join(_directory, "node.dcf");
        await File.WriteAllTextAsync(path, text, Token);
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        change(opened.Configuration!);

        await _service.SaveAsync(opened, path, Token);

        string[] before = text.ReplaceLineEndings("\n").Split('\n');
        string[] after = (await File.ReadAllTextAsync(path, Token)).ReplaceLineEndings("\n").Split('\n');
        return (Without(before, after), Without(after, before), after);
    }

    // The lines of one text that the other does not have, each as often as it has them less.
    private static List<string> Without(string[] lines, string[] other)
    {
        List<string> rest = [.. lines];
        foreach (string line in other)
        {
            rest.Remove(line);
        }

        return rest;
    }

    private static string Corpus(string name) => File.ReadAllText(RoundTripCorpus.Get(name).Path);

    public static TheoryData<string, string, string, string> Fields()
    {
        var data = new TheoryData<string, string, string, string>();
        foreach (string file in new[] { "lf.dcf", "crlf.dcf", "comments.dcf" })
        {
            data.Add(file, "NodeID", "NodeID=5", "NodeID=9");
            data.Add(file, "Baudrate", "Baudrate=250", "Baudrate=125");
            data.Add(file, "NodeName", "NodeName=Valve 5", "NodeName=Pump 9");
            data.Add(file, "NetworkName", "NetworkName=Test Network", "NetworkName=Line 2");
            data.Add(file, "NetNumber", "NetNumber=1", "NetNumber=7");
            data.Add(file, "CANopenManager", "CANopenManager=0", "CANopenManager=1");
        }

        return data;
    }

    private static void Change(DeviceCommissioning commissioning, string field)
    {
        switch (field)
        {
            case "NodeID":
                commissioning.NodeId = 9;
                break;
            case "Baudrate":
                commissioning.Baudrate = 125;
                break;
            case "NodeName":
                commissioning.NodeName = "Pump 9";
                break;
            case "NetworkName":
                commissioning.NetworkName = "Line 2";
                break;
            case "NetNumber":
                commissioning.NetNumber = 7;
                break;
            default:
                commissioning.CANopenManager = true;
                break;
        }
    }

    [Theory]
    [MemberData(nameof(Fields))]
    public async Task Each_entry_changes_its_line_and_the_stamp(string file, string field, string before, string after)
    {
        string text = Corpus(file);

        (List<string> removed, List<string> added, _) = await SaveAsync(text, dcf => Change(dcf.DeviceCommissioning, field));

        added.Should().BeEquivalentTo([after, .. Stamp]);
        removed.Should().Contain(before).And.HaveCount(3, "the entry and the two lines of the stamp");
    }

    [Theory]
    [InlineData("lf.dcf")]
    [InlineData("comments.dcf")]
    public async Task A_key_the_file_lacks_is_added_to_the_section_in_the_order_of_the_writer(string file)
    {
        string text = Corpus(file);

        (_, List<string> added, string[] after) = await SaveAsync(text, dcf => dcf.DeviceCommissioning.LssSerialNumber = 4660);

        added.Should().BeEquivalentTo(["LSS_SerialNumber=4660", .. Stamp]);
        Array.IndexOf(after, "LSS_SerialNumber=4660").Should().Be(Array.IndexOf(after, "CANopenManager=0") + 1);
    }

    [Fact]
    public async Task An_emptied_name_and_network_number_stay_as_keys_without_a_value()
    {
        (_, List<string> added, _) = await SaveAsync(Corpus("lf.dcf"), dcf =>
        {
            dcf.DeviceCommissioning.NodeName = string.Empty;
            dcf.DeviceCommissioning.NetworkName = string.Empty;
            dcf.DeviceCommissioning.NetNumber = 0;
        });

        added.Should().BeEquivalentTo(["NodeName=", "NetworkName=", "NetNumber=0", .. Stamp]);
    }

    [Fact]
    public async Task A_removed_serial_number_takes_its_line_with_it()
    {
        string text = Corpus("lf.dcf").Replace("CANopenManager=0", "CANopenManager=0\nLSS_SerialNumber=0x10", StringComparison.Ordinal);

        (List<string> removed, List<string> added, _) = await SaveAsync(text, dcf => dcf.DeviceCommissioning.LssSerialNumber = null);

        removed.Should().Contain("LSS_SerialNumber=0x10");
        added.Should().BeEquivalentTo(Stamp);
    }

    [Fact]
    public async Task The_spelling_of_the_section_and_of_its_keys_and_the_notation_of_its_numbers_stay()
    {
        // CiA 306 spells the section with one m; files with two, and other cases of the keys, occur.
        string text = Corpus("lf.dcf")
            .Replace("[DeviceComissioning]", "[DeviceCommissioning]", StringComparison.Ordinal)
            .Replace("NodeID=5", "NodeId = 0x05", StringComparison.Ordinal)
            .Replace("Baudrate=250", "BaudRate = 250", StringComparison.Ordinal)
            .Replace("NetNumber=1", "netnumber=0x01", StringComparison.Ordinal);

        (_, List<string> added, string[] after) = await SaveAsync(text, dcf =>
        {
            dcf.DeviceCommissioning.NodeId = 9;
            dcf.DeviceCommissioning.Baudrate = 125;
            dcf.DeviceCommissioning.NetNumber = 3;
        });

        added.Should().BeEquivalentTo(["NodeId = 0x09", "BaudRate = 125", "netnumber=0x03", .. Stamp]);
        after.Should().Contain("[DeviceCommissioning]").And.NotContain("[DeviceComissioning]");
    }

    [Fact]
    public async Task The_values_that_follow_the_node_id_change_their_lines_too()
    {
        string text = Corpus("lf.dcf")
            .Replace("DefaultValue=0\nLowLimit", "DefaultValue=$NODEID+0x180\nParameterValue=0x185\nLowLimit", StringComparison.Ordinal);
        text.Should().Contain("ParameterValue=0x185", "the fixture has the line that is replaced");

        (_, List<string> added, _) = await SaveAsync(text, dcf =>
        {
            foreach (FollowedValue value in DcfFromEds.FollowNodeId(dcf, 5, 9))
            {
                dcf.ObjectDictionary.Objects[value.Index].ParameterValue = value.Value;
            }

            dcf.DeviceCommissioning.NodeId = 9;
        });

        added.Should().BeEquivalentTo(["NodeID=9", "ParameterValue=0x189", .. Stamp]);
    }

    [Fact]
    public async Task Following_values_of_sub_objects_and_a_compact_array_are_saved()
    {
        string text = Corpus("lf.dcf")
            .Replace("[ManufacturerObjects]\nSupportedObjects=1\n1=0x2000", "[ManufacturerObjects]\nSupportedObjects=2\n1=0x2000\n2=0x2005", StringComparison.Ordinal)
            + "\n[2005]\nParameterName=Compact\nObjectType=0x8\nDataType=0x0007\nAccessType=rw\nDefaultValue=$NODEID+0x10\nPDOMapping=0\nCompactSubObj=2\n"
            + "\n[2005Value]\nNrOfEntries=2\n1=0x15\n2=0x77\n";

        (_, _, string[] after) = await SaveAsync(text, dcf =>
        {
            foreach (FollowedValue value in DcfFromEds.FollowNodeId(dcf, 5, 9))
            {
                dcf.ObjectDictionary.Objects[value.Index].SubObjects[value.SubIndex!.Value].ParameterValue = value.Value;
            }

            dcf.DeviceCommissioning.NodeId = 9;
        });

        after.Should().Contain(["1=0x19", "2=0x77"]).And.NotContain("1=0x15");
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
