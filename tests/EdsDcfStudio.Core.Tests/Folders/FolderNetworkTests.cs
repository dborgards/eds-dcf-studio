using System.Text.Json;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Tests.Reports;

namespace EdsDcfStudio.Core.Tests.Folders;

public sealed class FolderNetworkTests
{
    private const ushort Unsigned32 = CanOpenDataType.Unsigned32;
    private static readonly string Root = Path.Join(Path.GetTempPath(), "my line");

    private static DeviceDocument Device(byte nodeId, uint netNumber, params (ushort Index, byte? SubIndex, string? Default, string? Configured)[] values)
    {
        var configuration = new DeviceConfigurationFile();
        configuration.DeviceCommissioning.NodeId = nodeId;
        configuration.DeviceCommissioning.NetNumber = netNumber;
        Dictionary<ushort, CanOpenObject> objects = configuration.ObjectDictionary.Objects;
        foreach (var (index, subIndex, defaultValue, configured) in values)
        {
            if (!objects.TryGetValue(index, out CanOpenObject? entry))
            {
                objects[index] = entry = new CanOpenObject { Index = index, DataType = Unsigned32 };
            }

            if (subIndex is { } sub)
            {
                entry.SubObjects[sub] = new CanOpenSubObject { SubIndex = sub, DataType = Unsigned32, DefaultValue = defaultValue, ParameterValue = configured };
            }
            else
            {
                (entry.DefaultValue, entry.ParameterValue) = (defaultValue, configured);
            }
        }

        return DeviceDocument.ForConfiguration("node.dcf", DeviceDescriptionFormat.Dcf, configuration);
    }

    private static FolderFileResult Result(string relativePath, DeviceDocument document)
    {
        var file = new FolderFile(Path.Join(Root, relativePath), relativePath);
        DeviceDescriptionFormats.TryFromPath(relativePath, out DeviceDescriptionFormat format);
        if (document.Configuration is { } configuration)
        {
            document = DeviceDocument.ForConfiguration(file.FullPath, format, configuration);
        }

        return new FolderFileResult(file, format, null, DeviceDocumentError.Malformed, "not of interest here") { Node = NetworkDevice.Of(file, document) };
    }

    private static string[] Conflicts(params DeviceDocument[] devices)
        => [.. FolderNetwork.Of(devices.Select((d, i) => Result($"{(char)('a' + i)}.dcf", d)))
            .SelectMany(n => n.Conflicts)
            .Select(c => $"{c.Kind} {c.Number}: {string.Join(", ", c.Places.Select(p => p.Node.File.RelativePath + (p.Sent is { } sent ? " " + sent.Location : string.Empty)))}")];

    [Fact]
    public void Two_devices_with_the_same_node_id_are_one_conflict_whatever_can_ids_follow_from_it()
        => Conflicts(
            Device(5, 0, (0x1014, null, "$NODEID+0x80", null)),
            Device(6, 0, (0x1014, null, "$NODEID+0x80", null)),
            Device(5, 0, (0x1014, null, "$NODEID+0x80", null)))
            .Should().Equal("NodeId 5: a.dcf, c.dcf");

    [Fact]
    public void A_can_id_that_two_devices_send_with_is_a_conflict_that_names_the_parameters()
        => Conflicts(
            Device(65, 0, (0x1800, 1, "$NODEID+0x1C0", null)),
            Device(1, 0, (0x1801, 1, "$NODEID+0x280", null), (0x1802, 1, "$NODEID+0x200", null)))
            .Should().Equal("Identifier 0x201: a.dcf 0x1800:01, b.dcf 0x1802:01");

    [Fact]
    public void The_configured_value_counts_before_the_default()
    {
        DeviceDocument first = Device(1, 0, (0x1800, 1, "$NODEID+0x180", "0x205"));

        Conflicts(first, Device(2, 0, (0x1800, 1, "$NODEID+0x180", " 0x205 "))).Should().Equal("Identifier 0x205: a.dcf 0x1800:01, b.dcf 0x1800:01");
        Conflicts(first, Device(2, 0, (0x1800, 1, "0x205", "0x182"))).Should().BeEmpty();
    }

    [Theory]
    [InlineData("0x80000181", "0x181", "an identifier that is switched off is not sent")]
    [InlineData("0x20000181", "0x181", "29 bits and 11 bits are two identifiers")]
    [InlineData("0x1181", "0x1181", "an identifier that does not fit its frame is reported in the file itself")]
    [InlineData("text", "text", "a value without a number says nothing")]
    [InlineData("", "", "nor does none")]
    public void What_is_not_sent_or_not_the_same_is_no_conflict(string first, string second, string why)
        => Conflicts(Device(1, 0, (0x1800, 1, first, null)), Device(2, 0, (0x1800, 1, second, null))).Should().BeEmpty(why);

    [Fact]
    public void A_frame_one_device_sends_may_be_received_by_others()
        => Conflicts(
            Device(1, 0, (0x1800, 1, "0x181", null)),
            Device(2, 0, (0x1400, 1, "0x181", null)),
            Device(3, 0, (0x1400, 1, "0x181", null)))
            .Should().BeEmpty();

    [Fact]
    public void Two_producers_of_sync_and_two_clients_of_one_sdo_server_are_conflicts()
        => Conflicts(
            Device(1, 0, (0x1005, null, "0x40000080", null), (0x1280, 1, "0x60A", null), (0x1280, 2, "0x58A", null)),
            Device(2, 0, (0x1005, null, "0x40000080", null), (0x1280, 1, "0x60A", null), (0x1280, 2, "0x58A", null)),
            Device(3, 0, (0x1005, null, "0x80", null)))
            .Should().Equal("Identifier 0x080: a.dcf 0x1005, b.dcf 0x1005", "Identifier 0x60A: a.dcf 0x1280:01, b.dcf 0x1280:01");

    [Fact]
    public void An_identifier_of_29_bits_is_written_with_all_its_digits()
        => Conflicts(Device(1, 0, (0x1800, 1, "0x20012345", null)), Device(2, 0, (0x1800, 1, "0x20012345", null)))
            .Should().Equal("Identifier 0x00012345: a.dcf 0x1800:01, b.dcf 0x1800:01");

    [Fact]
    public void The_two_frames_of_an_srdo_are_compared_when_it_is_sent()
    {
        static DeviceDocument Safety(byte nodeId, string direction, string inverted = "0x102")
            => Device(nodeId, 0, (0x1301, 1, direction, null), (0x1301, 5, "0x101", null), (0x1301, 6, inverted, null));

        Conflicts(Safety(1, "1"), Safety(2, "1")).Should().Equal("Identifier 0x101: a.dcf 0x1301:05, b.dcf 0x1301:05", "Identifier 0x102: a.dcf 0x1301:06, b.dcf 0x1301:06");
        Conflicts(Safety(1, "1"), Safety(2, "2")).Should().BeEmpty("the other one receives it");
        Conflicts(Safety(1, "1", "text"), Safety(2, "1", "0x1102")).Should().Equal("Identifier 0x101: a.dcf 0x1301:05, b.dcf 0x1301:05");
        Conflicts(Safety(1, "1", ""), Safety(2, "1")).Should().ContainSingle("one file has no second COB-ID");
    }

    [Fact]
    public void A_network_is_a_network_number_with_two_devices_or_more_in_subfolders_of_any_depth()
    {
        IReadOnlyList<FolderNetwork> networks = FolderNetwork.Of([
            Result("a.dcf", Device(1, 2)),
            Result("x/b/c/d.dcf", Device(2, 2)),
            Result("x/e/c/d.dcf", Device(1, 2)),
            Result("x/f.dcf", Device(1, 0)),
            Result("y/f.dcf", Device(3, 0)),
            Result("y/g.dcf", Device(1, 7)),
        ]);

        networks.Select(n => (n.NetNumber, n.Nodes.Count)).Should().Equal((0UL, 2), (2UL, 3));
        networks[0].Conflicts.Should().BeEmpty();
        networks[1].Conflicts.Should().ContainSingle().Which.Places.Select(p => p.Node.File.RelativePath).Should().Equal("a.dcf", "x/e/c/d.dcf");
    }

    [Fact]
    public void A_file_without_a_node_id_is_no_device_of_a_network()
    {
        Result("a.dcf", Device(0, 0)).Node.Should().BeNull();
        Result("a.dcf", Device(128, 0)).Node.Should().BeNull();
        Result("a.eds", DeviceDocument.ForNewDataSheet("a.eds", new ElectronicDataSheet())).Node.Should().BeNull();
    }

    [Fact]
    public void A_configuration_and_the_file_it_was_converted_to_are_one_device_in_any_folder()
        => FolderNetwork.Of([Result("a/valve.dcf", Device(5, 0)), Result("b/valve.xdc", Device(5, 0)), Result("pump.dcf", Device(6, 0))])
            .Should().ContainSingle().Which.Nodes.Select(n => n.File.RelativePath).Should().Equal("a/valve.dcf", "pump.dcf");

    [Fact]
    public void Two_files_of_one_format_are_two_devices_even_with_the_same_name_and_a_conversion_beside_them()
        => FolderNetwork.Of([Result("a/node.xdc", Device(5, 0)), Result("b/node.dcf", Device(5, 0)), Result("c/node.dcf", Device(5, 0))])
            .Should().ContainSingle().Which.Conflicts.Should().ContainSingle()
            .Which.Places.Select(p => p.Node.File.RelativePath).Should().Equal("b/node.dcf", "c/node.dcf");

    [Fact]
    public void Files_with_another_node_name_are_no_conversions_of_each_other()
    {
        DeviceDocument named = Device(5, 0);
        named.Commissioning!.NodeName = "Gate";

        FolderNetwork.Of([Result("a/node.dcf", named), Result("b/node.xdc", Device(5, 0))]).Should().ContainSingle().Which.Conflicts.Should().ContainSingle();
    }

    [Fact]
    public async Task A_folder_run_compares_the_devices_of_dcf_and_xdc_files()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string folder = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string dcf = await File.ReadAllTextAsync(TestFiles.PathOf("safety-encoder.dcf"), token);
            await File.WriteAllTextAsync(Path.Join(folder, "gate.dcf"), dcf, token);
            DeviceConfigurationFile other = CanOpenFile.Dcf.ReadString(dcf);
            other.DeviceCommissioning.NodeId = 6;
            await File.WriteAllTextAsync(Path.Join(folder, "door.xdc"), CanOpenFile.Xdc.WriteToString(other), token);

            other.DeviceCommissioning.NodeId = 5;
            Directory.CreateDirectory(Path.Join(folder, "converted", "deep"));
            await File.WriteAllTextAsync(Path.Join(folder, "converted", "deep", "gate.xdc"), CanOpenFile.Xdc.WriteToString(other), token);

            var validator = new FolderValidator(new DeviceDocumentService());
            List<FolderFileResult> results = [];
            await foreach (FolderFileResult result in validator.ValidateAsync(FolderValidator.List(folder, token), null, "1.0", DateTimeOffset.UnixEpoch, token))
            {
                results.Add(result);
            }

            FolderNetwork network = FolderNetwork.Of(results).Should().ContainSingle().Subject;
            network.NetNumber.Should().Be(1);
            results.Should().HaveCount(3);
            network.Nodes.Select(n => n.NodeId).Should().BeEquivalentTo([(byte)5, (byte)6], "the converted file is the same device");
            network.Conflicts.Should().Contain(c => c.Number == "0x101").And.Contain(c => c.Number == "0x102");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ── Reports ───────────────────────────────────────────────────────────────────

    private static FolderReport Report(params FolderFileResult[] files)
        => new(Root, "EdsDcf Studio", "1.0", DateTimeOffset.UnixEpoch, false, false, true, 0, files);

    private static FolderReport ReportWithConflicts() => Report(
        Result("line|1/a.dcf", Device(1, 3, (0x1800, 1, "0x205", null))),
        Result("line|1/b.dcf", Device(2, 3, (0x1801, 1, "0x205", null))),
        Result("line|1/c<.dcf", Device(2, 3)),
        Result("x.dcf", Device(1, 0)),
        Result("y.dcf", Device(2, 0)));

    [Fact]
    public void The_text_reports_list_the_networks_and_their_conflicts()
    {
        string markdown = FolderReportFormats.Render(ReportWithConflicts(), ReportFormat.Markdown);
        markdown.Should().Contain("## Devices in the same network\n\n- No network number: 2 devices, 0 conflicts\n- Network number 3: 3 devices, 2 conflicts\n");
        markdown.Should().Contain("| Node-ID 2 is used by several devices | line\\|1/b.dcf |  |\n");
        markdown.Should().Contain("| CAN-ID 0x205 is sent by several devices | line\\|1/a.dcf | 0x1800:01 |\n| CAN-ID 0x205 is sent by several devices | line\\|1/b.dcf | 0x1801:01 |\n");

        string html = FolderReportFormats.Render(ReportWithConflicts(), ReportFormat.Html);
        html.Should().Contain("<li>Network number 3: 3 devices, 2 conflicts</li>");
        html.Should().Contain("<tr><td class=\"error\">Node-ID 2 is used by several devices</td><td><code>line|1/c&lt;.dcf</code></td><td></td></tr>");
        html.Should().Contain("<td><code>line|1/b.dcf</code></td><td>0x1801:01</td>");
    }

    [Theory]
    [InlineData(ReportFormat.Markdown)]
    [InlineData(ReportFormat.Html)]
    public void The_text_reports_say_when_there_is_no_conflict_and_nothing_without_a_network(ReportFormat format)
    {
        FolderReportFormats.Render(Report(Result("a.dcf", Device(1, 0)), Result("b.dcf", Device(2, 0))), format)
            .Should().Contain("No network number: 2 devices, 0 conflicts").And.NotContain("Conflict |").And.NotContain("<th>Conflict");
        FolderReportFormats.Render(Report(Result("a.dcf", Device(1, 0))), format).Should().NotContain("same network");
    }

    [Fact]
    public void The_json_report_has_the_networks()
    {
        using var json = JsonDocument.Parse(FolderReportFormats.Render(ReportWithConflicts(), ReportFormat.Json));
        JsonElement network = json.RootElement.GetProperty("networks")[1];

        network.GetProperty("netNumber").GetUInt32().Should().Be(3);
        network.GetProperty("devices")[2].GetProperty("nodeId").GetInt32().Should().Be(2);
        network.GetProperty("devices")[2].GetProperty("path").GetString().Should().Be("line|1/c<.dcf");
        JsonElement[] conflicts = [.. network.GetProperty("conflicts").EnumerateArray()];
        conflicts.Select(c => (c.GetProperty("kind").GetString(), c.GetProperty("value").GetString())).Should().Equal(("nodeId", "2"), ("canId", "0x205"));
        conflicts[0].GetProperty("places")[0].GetProperty("location").ValueKind.Should().Be(JsonValueKind.Null);
        conflicts[1].GetProperty("places")[1].GetProperty("location").GetString().Should().Be("0x1801:01");
    }

    [Fact]
    public void The_sarif_report_marks_every_file_of_a_conflict()
    {
        using var json = JsonDocument.Parse(FolderReportFormats.Render(ReportWithConflicts(), ReportFormat.Sarif));
        JsonElement run = json.RootElement.GetProperty("runs")[0];
        string?[] rules = [.. run.GetProperty("tool").GetProperty("driver").GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("id").GetString())];
        JsonElement[] results = [.. run.GetProperty("results").EnumerateArray().Where(r => r.GetProperty("ruleId").GetString()!.StartsWith("NETWORK", StringComparison.Ordinal))];

        rules.Should().Equal("FOLDER-MALFORMED", "NETWORK-CAN-ID", "NETWORK-NODE-ID");
        results.Should().OnlyContain(r => rules[r.GetProperty("ruleIndex").GetInt32()] == r.GetProperty("ruleId").GetString());
        results.Select(r => (r.GetProperty("ruleId").GetString(), r.GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("artifactLocation").GetProperty("index").GetInt32()))
            .Should().Equal(("NETWORK-NODE-ID", 1), ("NETWORK-NODE-ID", 2), ("NETWORK-CAN-ID", 0), ("NETWORK-CAN-ID", 1));
        results[0].GetProperty("locations")[0].TryGetProperty("logicalLocations", out _).Should().BeFalse();
        results[2].GetProperty("locations")[0].GetProperty("logicalLocations")[0].GetProperty("fullyQualifiedName").GetString().Should().Be("0x1800:01");
        results[2].GetProperty("message").GetProperty("text").GetString().Should().Be("CAN-ID 0x205 is sent by several devices; also in line|1/b.dcf");
    }

    [Fact]
    public void The_sarif_message_of_a_conflict_with_many_files_names_some()
    {
        FolderFileResult[] files = [.. Enumerable.Range(1, 8).Select(i => Result($"{i}.dcf", Device(5, 0)))];

        FolderReportFormats.Render(Report(files), ReportFormat.Sarif).Should()
            .Contain("Node-ID 5 is used by several devices; also in 1.dcf, 2.dcf, 3.dcf, 4.dcf, 5.dcf and 2 more files");
    }

    [Fact]
    public void The_PDF_says_the_same()
    {
        FolderReport[] reports = [ReportWithConflicts(), Report(Result("a.dcf", Device(1, 0)), Result("b.dcf", Device(2, 0)))];

        reports.Should().AllSatisfy(r => FolderReportFormats.Document(r).ShouldSayWhat(FolderReportFormats.Render(r, ReportFormat.Markdown)));
    }

    [Fact]
    public void Only_known_rates_in_the_same_network_compete()
    {
        DeviceDocument a = Device(1, 3);
        DeviceDocument b = Device(2, 3);
        DeviceDocument c = Device(3, 4);
        a.Commissioning!.Baudrate = 250;
        b.Commissioning!.Baudrate = 500;
        c.Commissioning!.Baudrate = 1000;
        Conflicts(a, b, c, Device(4, 3)).Should().Equal("BitRate 250, 500: a.dcf, b.dcf");
        var report = Report(Result("a.dcf", a), Result("b.xdc", b));
        FolderReportFormats.Render(report, ReportFormat.Json).Should().Contain("bitRate");
        FolderReportFormats.Render(report, ReportFormat.Sarif).Should().Contain("NETWORK-BIT-RATE");
        FolderReportFormats.Render(report, ReportFormat.Html).Should().Contain("250 kbit/s");
        FolderReportFormats.Document(report).ShouldSayWhat(FolderReportFormats.Render(report, ReportFormat.Markdown));
        b.Commissioning.Baudrate = 250;
        Conflicts(a, b, c).Should().BeEmpty();
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("Baudrate=bad", null)]
    [InlineData("Baudrate=250", 250)]
    [InlineData("Baudrate=250 ; note", null)]
    [InlineData("Baudrate=250\n[broken\nBaudrate=125", 250)]
    [InlineData("Baudrate=125\nBaudrate=250", 250)]
    [InlineData("Baudrate=500\n[DeviceComissioning]\nBaudrate=250", 250)]
    [InlineData("Baudrate=250\nBaudrate=bad", null)]
    [InlineData("[DeviceCommissioning]\nBaudrate=250", null)]
    public void Reader_defaults_are_not_evidence_of_a_configured_rate(string field, int? expected)
    {
        var file = new FolderFile("a.dcf", "a.dcf");
        var text = File.ReadAllText(TestFiles.PathOf("sample-node.dcf")).Replace("Baudrate=250", field, StringComparison.Ordinal);
        var document = DeviceDocument.ForConfiguration("a.dcf", DeviceDescriptionFormat.Dcf, CanOpenFile.Dcf.ReadString(text));
        ((int?)NetworkDevice.Of(file, document)!.BitRate).Should().Be(expected);
    }

    [Fact]
    public void An_assumed_node_id_is_excluded_until_the_user_assigns_it()
    {
        var file = new FolderFile("a.dcf", "a.dcf");
        var text = File.ReadAllText(TestFiles.PathOf("sample-node.dcf")).Replace("NodeID=5", "", StringComparison.Ordinal);
        var model = CanOpenFile.Dcf.ReadString(text);
        var document = DeviceDocument.ForConfiguration("a.dcf", DeviceDescriptionFormat.Dcf, model);
        NetworkDevice.Of(file, document).Should().BeNull();
        model.DeviceCommissioning.NodeId = 1;
        NetworkDevice.Of(file, document)!.NodeId.Should().Be(1);
    }

    [Fact]
    public void Full_width_networks_do_not_fall_into_network_zero()
    {
        var file = new FolderFile("a.xdc", "a.xdc");
        var text = File.ReadAllText(TestFiles.PathOf("roundtrip/crlf.xdc"))
            .Replace("networkNumber=\"1\"", "networkNumber=\"4294967296\"", StringComparison.Ordinal);
        var document = DeviceDocument.ForConfiguration("a.xdc", DeviceDescriptionFormat.Xdc, CanOpenFile.Xdc.ReadString(text));
        NetworkDevice.Of(file, document)!.NetNumber.Should().Be(4294967296UL);
    }

    private static DeviceDocument AtRate(ushort rate, DeviceDocument device)
    {
        device.Commissioning!.Baudrate = rate;
        return device;
    }

    [Fact]
    public void A_dcf_and_an_xdc_of_one_device_that_differ_are_reported_as_variants_and_not_as_two_devices()
    {
        FolderFileResult[] files =
        [
            Result("a/valve.dcf", AtRate(250, Device(5, 0, (0x1800, 1, "0x185", null)))),
            Result("b/valve.xdc", AtRate(500, Device(5, 0, (0x1800, 1, "0x185", null), (0x1801, 1, "0x285", null)))),
        ];

        FolderNetwork network = FolderNetwork.Of(files).Should().ContainSingle().Subject;

        network.Nodes.Should().ContainSingle();
        NetworkConflict conflict = network.Conflicts.Should().ContainSingle().Subject;
        (conflict.Kind, conflict.Number).Should().Be((NetworkConflictKind.Variants, "5"));
        conflict.Places.Select(p => (p.Node.File.RelativePath, p.Detail(conflict.Kind))).Should().Equal(
            ("a/valve.dcf", "250 kbit/s"), ("b/valve.xdc", "500 kbit/s, 0x285 (0x1801:01)"));

        FolderReportFormats.Render(Report(files), ReportFormat.Markdown).Should()
            .Contain("| DCF and XDC of node 5 contradict each other | b/valve.xdc | 500 kbit/s, 0x285 (0x1801:01) |\n");
        FolderReportFormats.Render(Report(files), ReportFormat.Html).Should().Contain("contradict each other").And.Contain("1 device, 1 conflict");
        FolderReportFormats.Render(Report(files), ReportFormat.Json).Should().Contain("\"kind\": \"variants\"");
        FolderReportFormats.Render(Report(files), ReportFormat.Sarif).Should().Contain("NETWORK-VARIANTS")
            .And.Contain("DCF and XDC of node 5 contradict each other (250 kbit/s); also in b/valve.xdc");
    }

    [Fact]
    public void A_file_without_a_bit_rate_does_not_contradict_and_one_match_makes_a_conversion()
    {
        FolderNetwork.Of([Result("a/v.dcf", AtRate(250, Device(5, 0))), Result("b/v.xdc", AtRate(0, Device(5, 0)))]).Should().BeEmpty();
        FolderNetwork.Of([
            Result("a/v.dcf", AtRate(250, Device(5, 0))), Result("b/v.dcf", AtRate(500, Device(5, 0))), Result("c/v.xdc", AtRate(500, Device(5, 0))),
        ]).Should().ContainSingle().Which.Conflicts.Select(c => c.Kind).Should().Equal(NetworkConflictKind.NodeId, NetworkConflictKind.BitRate);
    }

    // The two that agree have to say what the third lacks: it has nothing of its own to show.
    [Fact]
    public void What_one_variant_lacks_is_named_at_each_of_the_others()
    {
        (ushort, byte?, string?, string?) sender = (0x1800, 1, "0x190", null);

        FolderNetwork.Of([
            Result("a/v.dcf", Device(5, 0, sender)), Result("b/v.dcf", Device(5, 0, sender)), Result("c/v.xdc", Device(5, 0)),
        ]).Single().Conflicts.Single(c => c.Kind == NetworkConflictKind.Variants).Places.Select(p => p.Difference).Should().Equal(
            "0x190 (0x1800:01)", "0x190 (0x1800:01)", null);
    }

    [Fact]
    public void Many_senders_of_one_variant_are_named_in_part()
        => FolderNetwork.Of([
            Result("v.dcf", Device(5, 0)),
            Result("v.xdc", Device(5, 0, [.. Enumerable.Range(0, 7).Select<int, (ushort, byte?, string?, string?)>(i => ((ushort)(0x1800 + i), 1, $"0x{0x190 + i:X}", null))])),
        ]).Single().Conflicts.Single().Places.Select(p => p.Difference).Should().Equal(
            null, "0x190 (0x1800:01), 0x191 (0x1801:01), 0x192 (0x1802:01), 0x193 (0x1803:01), 0x194 (0x1804:01), …");

    [Theory]
    [InlineData("machine-4711.dcf")]
    [InlineData("safety-encoder.dcf")]
    [InlineData("convert-node.dcf")]
    [InlineData("sample-nodeid.dcf")]
    [InlineData("sample-node.dcf")]
    public async Task What_the_studio_converts_does_not_contradict_its_source(string name)
    {
        var service = new DeviceDocumentService();
        DeviceDocument source = await service.OpenAsync(TestFiles.PathOf(name), TestContext.Current.CancellationToken);

        FolderNetwork.Of([Result("a/node.dcf", source), Result("b/node.xdc", service.Convert(source).Document)]).Should().BeEmpty();
    }

    // The format of the first file counts for a device, so the order decides which of the two is asked.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_conversion_without_a_bit_rate_does_not_hide_the_rate_of_the_original(bool withoutFirst)
    {
        FolderFileResult without = Result(withoutFirst ? "a/node.dcf" : "b/node.dcf", AtRate(0, Device(5, 1)));
        FolderFileResult stated = Result(withoutFirst ? "b/node.xdc" : "a/node.xdc", AtRate(500, Device(5, 1)));
        FolderFileResult other = Result("c/other.dcf", AtRate(250, Device(6, 1)));

        FolderNetwork network = FolderNetwork.Of(withoutFirst ? [without, stated, other] : [stated, without, other]).Should().ContainSingle().Subject;

        network.Nodes.Should().HaveCount(2, "the device counts once");
        NetworkConflict conflict = network.Conflicts.Should().ContainSingle().Subject;
        conflict.Kind.Should().Be(NetworkConflictKind.BitRate);
        conflict.Places.Select(p => p.Node.File.RelativePath).Should().Equal(stated.File.RelativePath, "c/other.dcf");
    }

    // Two devices may receive one frame, but two files of one device cannot both be right.
    [Theory]
    [InlineData((ushort)0x1400, "0x205", "0x321", "0x321 (0x1400:01)")]
    [InlineData((ushort)0x1600, "0x20000010", "0x20010010", "0x20010010 (0x1600:01)")]
    public void Variants_differ_in_what_a_PDO_receives_with_or_carries(ushort index, string dcf, string xdc, string difference)
    {
        DeviceDocument With(string value)
        {
            (ushort, byte?, string?, string?)[] pdo = [(0x1400, 1, "0x205", null), (0x1600, 0, "1", null), (0x1600, 1, "0x20000010", null)];
            return Device(5, 0, [.. pdo.Select(p => p.Item1 == index && p.Item2 == 1 ? (p.Item1, p.Item2, value, p.Item4) : p)]);
        }

        FolderNetwork.Of([Result("a/v.dcf", With(dcf)), Result("b/v.xdc", With(dcf))]).Should().BeEmpty();
        FolderNetwork.Of([Result("a/v.dcf", With(dcf)), Result("b/w.dcf", With(dcf))]).Single().Conflicts.Select(c => c.Kind).Should().Equal(NetworkConflictKind.NodeId);

        FolderNetwork.Of([Result("a/v.dcf", With(dcf)), Result("b/v.xdc", With(xdc))]).Single()
            .Unresolved!.Places[1].Difference.Should().Be(difference);
    }

    [Theory]
    [InlineData("convert-node.dcf")]
    [InlineData("machine-4711.dcf")]
    [InlineData("sample-node.dcf")]
    [InlineData("sample-nodeid.dcf")]
    [InlineData("safety-encoder.dcf")]
    public async Task A_conversion_of_Studio_says_the_same_as_its_original(string name)
    {
        var service = new DeviceDocumentService();
        DeviceDocument dcf = await service.OpenAsync(TestFiles.PathOf(name), TestContext.Current.CancellationToken);
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Join(folder.FullName, Path.ChangeExtension(name, ".xdc"));
            await service.SaveAsync(service.Convert(dcf).Document, path, TestContext.Current.CancellationToken);
            DeviceDocument xdc = await service.OpenAsync(path, TestContext.Current.CancellationToken);

            FolderNetwork.Of([Result("a/" + name, dcf), Result("b/" + Path.GetFileName(path), xdc)]).Should().BeEmpty();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // What the export of a network relies on: the DBC file has the frames a device receives as well.
    [Fact]
    public void A_device_is_unchanged_only_with_the_same_PDOs()
    {
        var file = new FolderFile("a.dcf", "a.dcf");
        NetworkDevice Read(string received, string mapped)
            => NetworkDevice.Of(file, Device(5, 1, (0x1400, 1, received, null), (0x1600, 0, "1", null), (0x1600, 1, mapped, null)))!;

        NetworkDevice scanned = Read("$NODEID+0x200", "0x20000010");

        scanned.IsUnchangedIn(Read("0x205", "0x20000010")).Should().BeTrue("the notation does not matter");
        scanned.IsUnchangedIn(Read("0x321", "0x20000010")).Should().BeFalse();
        scanned.IsUnchangedIn(Read("0x205", "0x20010010")).Should().BeFalse();
        scanned.IsUnchangedIn(null).Should().BeFalse();
    }

    // Each CAN-ID is in both files, but it carries something else.
    [Fact]
    public void Variants_that_swap_the_CAN_IDs_of_two_PDOs_contradict_each_other()
    {
        FolderNetwork.Of([
            Result("a/v.dcf", Device(5, 0, (0x1800, 1, "0x185", null), (0x1801, 1, "0x285", null))),
            Result("b/v.xdc", Device(5, 0, (0x1800, 1, "0x285", null), (0x1801, 1, "0x185", null))),
        ]).Single().Unresolved!.Places.Select(p => p.Difference).Should().Equal(
            "0x185 (0x1800:01), 0x285 (0x1801:01)", "0x285 (0x1800:01), 0x185 (0x1801:01)");
    }

    [Fact]
    public void Variants_that_send_at_another_cycle_contradict_each_other()
    {
        DeviceDocument Every(string time) => Device(5, 0, (0x1800, 1, "0x185", null), (0x1800, 2, "255", null), (0x1800, 5, time, null));

        FolderNetwork.Of([Result("a/v.dcf", Every("100")), Result("b/v.xdc", Every("50"))]).Single()
            .Unresolved!.Places.Select(p => p.Difference).Should().Equal("100 ms (0x1800:05)", "50 ms (0x1800:05)");
    }

    // With one of two entries missing the PDO has no layout, and it is not in the DBC file.
    [Theory]
    [InlineData("2")]
    [InlineData("254")]
    public void Variants_that_count_other_mapping_entries_contradict_each_other(string count)
    {
        DeviceDocument Counting(string entries) => Device(5, 0, (0x1400, 1, "0x205", null), (0x1600, 0, entries, null), (0x1600, 1, "0x20000010", null));

        FolderNetwork.Of([Result("a/v.dcf", Counting("1")), Result("b/v.xdc", Counting(count))]).Single()
            .Unresolved!.Places[1].Difference.Should().Be($"{count} (0x1600:00)");
    }

    private static DeviceDocument Mapping(ushort dataType, byte nodeId = 5)
    {
        DeviceDocument device = Device(nodeId, 0, (0x1800, 1, "$NODEID+0x180", null), (0x1A00, 0, "1", null), (0x1A00, 1, "0x20000010", null), (0x2000, null, null, null));
        device.ObjectDictionary.Objects[0x2000].DataType = dataType;
        return device;
    }

    // The bits are the same, but FF FF is 65535 in one file and -1 in the other.
    [Theory]
    [InlineData("a/v.dcf", "b/v.xdc")]
    [InlineData("b/v.dcf", "a/v.xdc")]
    public void Variants_that_read_the_bits_of_an_object_differently_contradict_each_other(string dcf, string xdc)
    {
        FolderFileResult[] files = [Result(dcf, Mapping(CanOpenDataType.Unsigned16)), Result(xdc, Mapping(CanOpenDataType.Integer16)), Result("c/w.dcf", Mapping(CanOpenDataType.Unsigned16, 6))];

        FolderNetwork network = FolderNetwork.Of(files.OrderBy(f => f.File.RelativePath, StringComparer.Ordinal)).Single();

        network.Unresolved!.Places.Select(p => (p.Node.File.RelativePath, p.Difference)).Should().BeEquivalentTo(
            [(dcf, "0x20000010 UNSIGNED16 (0x1A00:01)"), (xdc, "0x20000010 INTEGER16 (0x1A00:01)")]);
        files[0].Node!.IsUnchangedIn(NetworkDevice.Of(files[0].File, Mapping(CanOpenDataType.Integer16))).Should().BeFalse();
        files[0].Node!.IsUnchangedIn(NetworkDevice.Of(files[0].File, Mapping(CanOpenDataType.Unsigned16))).Should().BeTrue();
    }

    // CiA 402: 0x60A8 is the unit of the position, here metres with the prefix milli or micro.
    [Fact]
    public void Variants_that_scale_an_object_differently_contradict_each_other()
    {
        DeviceDocument Drive(string unit)
        {
            DeviceDocument drive = Device(5, 0, (0x1000, null, "402", null), (0x1800, 1, "0x185", null), (0x1A00, 0, "1", null), (0x1A00, 1, "0x60640020", null), (0x6064, null, null, null), (0x60A8, null, unit, null));
            drive.ObjectDictionary.Objects[0x6064].DataType = CanOpenDataType.Integer32;
            return drive;
        }

        FolderNetwork.Of([Result("a/v.dcf", Drive("0xFD010000")), Result("b/v.xdc", Drive("0xFA010000"))]).Single()
            .Unresolved!.Places.Select(p => p.Difference).Should().Equal(
                "0x60640020 INTEGER32 × 0.001 m (0x1A00:01)", "0x60640020 INTEGER32 × 0.000001 m (0x1A00:01)");
        FolderNetwork.Of([Result("a/v.dcf", Drive("0xFD010000")), Result("b/v.xdc", Drive("0xFD010000"))]).Should().BeEmpty();
    }
}
