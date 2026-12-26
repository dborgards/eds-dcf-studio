using EdsDcfNet;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Core.Tests.Mapping;

/// <summary>Test cases of PDOs: running them, and the file they are kept in.</summary>
public sealed class PdoTestFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static readonly DeviceDocument First = PdoLayoutTests.Device((0x2000, CanOpenDataType.Unsigned16, 16), (0x2001, CanOpenDataType.Integer8, 8));

    private static PdoTestCase Case(string name = "Größe \"1\"")
        => PdoLayout.ReadAll(First)[0].Record(name, [0x00, 0x80, 0xFF]);

    private static PdoTestResult Run(PdoTestCase test, DeviceDocument device) => PdoTestFile.Run(device, [test]).Single();

    [Fact]
    public void A_recorded_case_passes_with_the_description_it_was_made_from()
    {
        PdoTestCase test = Case();

        test.Expected.Should().Equal(new PdoExpectation(0x2000, 0, "32768"), new PdoExpectation(0x2001, 0, "-1"));
        Run(test, First).Passed.Should().BeTrue();
    }

    [Fact]
    public void Another_data_type_place_or_mapping_fails()
    {
        PdoTestCase test = Case();

        Run(test, PdoLayoutTests.Device((0x2000, CanOpenDataType.Integer16, 16), (0x2001, CanOpenDataType.Integer8, 8)))
            .Deviations.Should().Equal(new PdoDeviation(test.Expected[0], 1, "-32768"));
        Run(test, PdoLayoutTests.Device((0x2001, CanOpenDataType.Integer8, 8), (0x2000, CanOpenDataType.Unsigned16, 16)))
            .Deviations.Select(d => d.Actual).Should().Equal("65408", "0");
        Run(test, PdoLayoutTests.Device((0x2000, CanOpenDataType.Unsigned16, 16)))
            .Deviations.Should().Equal(new PdoDeviation(test.Expected[1], null, null));

        PdoTestResult missing = Run(test, PdoLayoutTests.Device());
        (missing.IsPdoMissing, missing.Passed).Should().Be((true, false));
    }

    [Theory]
    [InlineData((byte)0, true)]
    [InlineData((byte)1, false)]
    public void A_new_REAL32_mapping_cannot_round_a_recorded_integer_into_a_match(byte low, bool passes)
    {
        DeviceDocument before = PdoLayoutTests.Device((0x2000, CanOpenDataType.Unsigned32, 32));
        DeviceDocument after = PdoLayoutTests.Device((0x0007, 0, 32), (0x2000, CanOpenDataType.Real32, 32));
        PdoTestCase test = PdoLayout.ReadAll(before)[0].Record("Moved", [low, 0, 0, 1, 0, 0, 0x80, 0x4B]);

        Run(test, before).Passed.Should().BeTrue();
        Run(test, after).Passed.Should().Be(passes);
    }

    [Theory]
    [InlineData("9007199254740993", false)]
    [InlineData("9007199254740992", true)]
    [InlineData("0x4340000000000000", true)]
    public void A_REAL64_matches_only_the_exact_expected_integer_or_bit_pattern(string expected, bool passes)
    {
        DeviceDocument device = PdoLayoutTests.Device((0x2000, CanOpenDataType.Real64, 64));
        PdoTestCase test = Case() with { Frame = [0, 0, 0, 0, 0, 0, 0x40, 0x43], Expected = [new PdoExpectation(0x2000, 0, expected)] };

        Run(test, device).Passed.Should().Be(passes);
    }

    [Fact]
    public void A_recorded_whole_REAL32_survives_the_file_without_decimal_rounding()
    {
        DeviceDocument device = PdoLayoutTests.Device((0x2000, CanOpenDataType.Real32, 32));
        PdoTestCase test = PdoLayout.ReadAll(device)[0].Record("Whole", [0xA3, 0x79, 0xEB, 0x4C]);

        test.Expected.Single().Value.Should().Be("123456792");
        Run(CanOpenPdoTests.Parse(PdoTestFile.Render([test])).Single(), device).Passed.Should().BeTrue();
    }

    [Fact]
    public void A_configuration_is_tested_with_the_mapping_it_configures()
    {
        DeviceDocument node = new DeviceDocumentService().CreateConfiguration(First, new DcfOptions(5, 250));
        PdoTestCase test = Case();
        Run(test, node).Passed.Should().BeTrue();

        // INTEGER8 at the place of the first object, in the configuration only.
        node.ObjectDictionary.Objects[0x1A00].SubObjects[1].ParameterValue = "0x20010008";

        Run(test, node).Deviations.Select(d => d.Expected.Address).Should().Contain("0x2000:00");
    }

    [Fact]
    public void An_object_that_was_added_behind_does_not_fail_a_case()
        => Run(Case(), PdoLayoutTests.Device((0x2000, CanOpenDataType.Unsigned16, 16), (0x2001, CanOpenDataType.Integer8, 8), (0x2002, CanOpenDataType.Unsigned8, 8)))
            .Passed.Should().BeTrue();

    [Fact]
    public void An_object_that_is_mapped_twice_is_told_apart_by_its_order()
    {
        DeviceDocument twice = PdoLayoutTests.Device((0x2000, CanOpenDataType.Unsigned8, 8), (0x2000, CanOpenDataType.Unsigned8, 8));
        PdoTestCase test = PdoLayout.ReadAll(twice)[0].Record("Twice", [1, 2]);

        test.Expected.Select(e => e.Value).Should().Equal("1", "2");
        Run(test, twice).Passed.Should().BeTrue();
    }

    [Fact]
    public void A_case_that_expects_nothing_cannot_be_recorded_and_does_not_pass()
    {
        PdoLayout layout = PdoLayout.ReadAll(First)[0];

        FluentActions.Invoking(() => layout.Record("One byte of two", [0xAA])).Should().Throw<ArgumentException>();
        Run(Case() with { Expected = [] }, First).Passed.Should().BeFalse();

        PdoTestCase first = layout.Record("The first object only", [1, 0]);
        first.Expected.Should().ContainSingle();
        Run(first, First).Passed.Should().BeTrue();
    }

    [Theory]
    [InlineData("010", 10, true)]
    [InlineData("08", 8, true)]
    [InlineData("010", 8, false)]
    public void An_expected_value_with_a_leading_zero_is_decimal(string expected, byte value, bool passes)
        => Run(Case() with { Frame = [value, 0, 0], Expected = [new PdoExpectation(0x2000, 0, expected)] }, First).Passed.Should().Be(passes);

    [Fact]
    public void A_REAL_with_a_fraction_is_recorded_as_it_reads_and_what_is_no_number_does_not_pass()
    {
        DeviceDocument real = PdoLayoutTests.Device((0x2000, CanOpenDataType.Real32, 32));
        PdoTestCase test = PdoLayout.ReadAll(real)[0].Record("Fraction", [0x00, 0x00, 0x20, 0x40]);

        test.Expected.Should().Equal(new PdoExpectation(0x2000, 0, "2.5"));
        Run(test, real).Passed.Should().BeTrue();
        Run(test with { Expected = [new PdoExpectation(0x2000, 0, "2.6")] }, real).Passed.Should().BeFalse();
        Run(test with { Expected = [new PdoExpectation(0x2000, 0, "x")] }, real).Passed.Should().BeFalse();
    }

    [Fact]
    public void The_file_is_JSON_that_reads_well()
    {
        PdoTestFile.Render([Case("Größe")]).Should().Be(
            """
            {
              "pdoTests": 1,
              "tests": [
                {
                  "name": "Größe",
                  "pdo": "TPDO1",
                  "frame": "00 80 FF",
                  "expected": [
                    {
                      "object": "0x2000:00",
                      "value": "32768"
                    },
                    {
                      "object": "0x2001:00",
                      "value": "-1"
                    }
                  ]
                }
              ]
            }

            """.ReplaceLineEndings("\n"));
        CanOpenPdoTests.Parse(PdoTestFile.Render([Case()])).Should().BeEquivalentTo([Case()]);
    }

    [Fact]
    public void A_file_written_by_hand_may_spell_things_its_own_way()
    {
        PdoTestCase test = CanOpenPdoTests.Parse("""{"pdoTests":1,"tests":[{"name":"a","pdo":"tpdo 1","frame":"0080FF","expected":[{"object":"0x2001:0","value":"0xff"}]}]}""")[0];

        test.Expected[0].Address.Should().Be("0x2001:00");
        Run(test, First).Passed.Should().BeTrue();
    }

    // What a file may hold is EdsDcfNet's to say; the studio tells one kind of error.
    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("""{"pdoTests":2,"tests":[]}""")]
    [InlineData("""{"pdoTests":1,"tests":[],"more":1}""")]
    [InlineData("""{"pdoTests":1,"tests":[{"name":"a","pdo":"TPDO1","frame":"00","expected":[]}]}""")]
    public async Task Anything_else_is_refused(string text)
    {
        string path = Path.Join(_folder, "other.json");
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);

        FluentActions.Invoking(() => PdoTestFile.Read(path)).Should().Throw<PdoTestFileException>().WithInnerException<FormatException>();
    }

    [Fact]
    public async Task A_change_keeps_what_was_added_to_the_file_meanwhile()
    {
        string path = Path.Join(_folder, "device" + PdoTestFile.Extension);
        await PdoTestFile.ChangeAsync(path, cases => [.. cases, Case("one")]);
        await File.WriteAllTextAsync(path, PdoTestFile.Render([Case("one"), Case("from elsewhere")]), TestContext.Current.CancellationToken);

        IReadOnlyList<PdoTestCase> now = await PdoTestFile.ChangeAsync(path, cases => [.. cases, Case("two")]);

        now.Select(c => c.Name).Should().Equal("one", "from elsewhere", "two");
        PdoTestFile.Read(path).Select(c => c.Name).Should().Equal("one", "from elsewhere", "two");
    }

    [Fact]
    public async Task Changes_at_the_same_time_are_all_kept()
    {
        string path = Path.Join(_folder, "device" + PdoTestFile.Extension);
        string[] names = [.. Enumerable.Range(1, 20).Select(i => $"case {i}")];

        await Task.WhenAll(names.Select(n => PdoTestFile.ChangeAsync(path, cases => [.. cases, Case(n)])));

        PdoTestFile.Read(path).Select(c => c.Name).Should().BeEquivalentTo(names);
    }

    [Fact]
    public async Task A_file_that_is_not_understood_is_left_alone()
    {
        string path = Path.Join(_folder, "other.json");
        await File.WriteAllTextAsync(path, "{ \"mine\": true }", TestContext.Current.CancellationToken);

        await FluentActions.Awaiting(() => PdoTestFile.ChangeAsync(path, cases => [.. cases, Case()])).Should().ThrowAsync<PdoTestFileException>();

        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Be("{ \"mine\": true }");
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_or_written_says_so()
    {
        FluentActions.Invoking(() => PdoTestFile.Read(Path.Join(_folder, "gone.json"))).Should().Throw<PdoTestFileException>();

        // A folder has the name.
        string path = Path.Join(_folder, "folder.json");
        Directory.CreateDirectory(path);
        await FluentActions.Awaiting(() => PdoTestFile.ChangeAsync(path, cases => [.. cases, Case()])).Should().ThrowAsync<PdoTestFileException>();
    }

    [Fact]
    public void A_received_PDO_is_named_as_such()
    {
        PdoTestCase test = Case() with { Direction = PdoDirection.Receive, Number = 12 };

        string text = PdoTestFile.Render([test]);

        text.Should().Contain("\"RPDO12\"");
        CanOpenPdoTests.Parse(text).Should().BeEquivalentTo([test]);
    }

    [Fact]
    public void The_cases_of_a_device_lie_beside_it()
        => PdoTestFile.PathFor(Path.Join(_folder, "valve.v1.eds")).Should().Be(Path.Join(_folder, "valve.v1.pdotests.json"));
}
