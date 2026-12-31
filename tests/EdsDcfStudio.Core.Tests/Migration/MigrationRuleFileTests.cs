using EdsDcfStudio.Core.Migration;
using static EdsDcfStudio.Core.Tests.Migration.MigrationDevice;

namespace EdsDcfStudio.Core.Tests.Migration;

public sealed class MigrationRuleFileTests : IDisposable
{
    private readonly string _path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.migration.json");

    public void Dispose() => File.Delete(_path);

    private const string Example = """
        {
          "dcfMigration": 1,
          "rules": [
            {
              "object": "0x2100:01",
              "movedTo": "0x2200:03"
            },
            {
              "object": "0x2300:00",
              "factor": 10,
              "offset": -0.5,
              "note": "bar → 0.1 bar"
            },
            {
              "object": "0x2400:00",
              "values": [
                {
                  "from": "3",
                  "to": "5"
                }
              ]
            }
          ]
        }

        """;

    [Fact]
    public void Rules_are_read_and_written_the_same()
    {
        IReadOnlyList<MigrationRule> rules = MigrationRuleFile.Parse(Example);

        rules.Select(r => (r.Object, r.MovedTo, r.Factor, r.Offset, r.Note)).Should().Equal(
            (At("0x2100:01"), At("0x2200:03"), null, null, ""), (At("0x2300"), null, 10m, -0.5m, "bar → 0.1 bar"), (At("0x2400"), null, null, null, ""));
        rules[2].Values.Should().Equal(new ValueReplacement("3", "5"));
        MigrationRuleFile.Render([.. rules.Reverse()]).Should().Be(Example.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("null", "empty")]
    [InlineData("{", "")]
    [InlineData("""{ "dcfMigration": 2, "rules": [] }""", "reads 1")]
    [InlineData("""{ "dcfMigration": 1, "rules": [], "more": 1 }""", "more")]
    [InlineData("""{ "dcfMigration": 1, "rules": [null] }""", "null")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "values": [null] }] }""", "null")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "2", "factor": 2 }] }""", "\"2\" is no object")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000" }] }""", "says nothing")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "factor": 0 }] }""", "is 0")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "values": [{ "from": "3", "to": "" }] }] }""", "value of the rule for 0x2000:00 is empty")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "values": [{ "from": " ", "to": "3" }] }] }""", "is empty")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "factor": 1.5e-28 }] }""", "1.5e-28")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "offset": 0.10000000000000000000000000001 }] }""", "28 decimal places")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "factor": 1e40 }] }""", "too large")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "factor": "2" }] }""", "no number")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "factor": 2 }, { "object": "2000:0", "factor": 3 }] }""", "two rules for 0x2000:00")]
    [InlineData("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "movedTo": "0x3000" }, { "object": "0x2001", "movedTo": "0x3000" }] }""", "to 0x3000:00")]
    public void What_is_not_understood_is_refused(string text, string reason)
        => ((Action)(() => MigrationRuleFile.Parse(text))).Should().Throw<MigrationRuleFileException>().WithMessage($"*{reason}*");

    [Fact]
    public void Zero_is_a_value()
        => MigrationRuleFile.Parse("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "values": [{ "from": "0", "to": "0x0" }] }] }""")[0].Values
            .Should().Equal(new ValueReplacement("0", "0x0"));

    [Fact]
    public async Task A_rule_is_added_replaced_and_taken_out()
    {
        (await MigrationRuleFile.PutAsync(_path, Rule("0x2001", factor: 2))).Should().HaveCount(1);
        await MigrationRuleFile.PutAsync(_path, Rule("0x2000", "0x3000"));
        (await MigrationRuleFile.PutAsync(_path, Rule("0x2001", factor: 3))).Select(r => (r.Object, r.Factor)).Should().Equal((At("0x2000"), null), (At("0x2001"), 3));

        await ((Func<Task>)(() => MigrationRuleFile.PutAsync(_path, Rule("0x2002", "0x3000")))).Should().ThrowAsync<MigrationRuleFileException>();
        await MigrationRuleFile.PutAsync(_path, Rule("0x2000"));

        MigrationRuleFile.Read(_path).Select(r => r.Object).Should().Equal(At("0x2001"));
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_or_written_says_why()
    {
        string folder = Path.Join(_path, "nowhere", "rules.json");

        ((Action)(() => MigrationRuleFile.Read(folder))).Should().Throw<MigrationRuleFileException>();
        await ((Func<Task>)(() => MigrationRuleFile.PutAsync(folder, Rule("0x2000", factor: 2)))).Should().ThrowAsync<MigrationRuleFileException>();
    }

    [Fact]
    public void The_file_is_looked_for_beside_the_new_EDS()
        => MigrationRuleFile.PathFor(Path.Join("devices", "valve-2.0.eds")).Should().Be(Path.Join("devices", "valve-2.0.migration.json"));

    [Fact]
    public async Task Rules_are_found_when_the_file_is_there()
    {
        string device = _path.Replace(MigrationRuleFile.Extension, ".eds", StringComparison.Ordinal);
        File.Copy(TestFiles.PathOf("valve-2.0.eds"), device);
        try
        {
            var service = new EdsDcfStudio.Core.Documents.DeviceDocumentService();
            var sheet = await service.OpenAsync(device, TestContext.Current.CancellationToken);
            MigrationRuleFile.Find(sheet).Should().BeNull();
            await MigrationRuleFile.PutAsync(_path, Rule("0x2000", factor: 10));
            MigrationRuleFile.Find(sheet).Should().Be(_path);
            MigrationRuleFile.Find(new MigrationDevice().Eds()).Should().BeNull("it was never saved");
        }
        finally
        {
            File.Delete(device);
        }
    }

    [Theory]
    [InlineData("0x2100:01", "0x2100:01")]
    [InlineData(" 2100:0xA ", "0x2100:0A")]
    [InlineData("0X21ff", "0x21FF:00")]
    [InlineData("210", null)]
    [InlineData(null, null)]
    public void Addresses_are_read_as_they_are_usually_written(string? text, string? expected)
        => (ParameterAddress.TryParse(text, out ParameterAddress address) ? address.ToString() : null).Should().Be(expected);

    // From the file to the value that is written: nothing on the way may round. A REAL64 has 1e22 exactly.
    [Fact]
    public void A_factor_of_the_file_is_the_one_that_is_calculated_with()
    {
        MigrationDevice device = new MigrationDevice().Var(0x2000, EdsDcfNet.CanOpenDataType.Real64, "1");
        IReadOnlyList<MigrationRule> rules = MigrationRuleFile.Parse("""{ "dcfMigration": 1, "rules": [{ "object": "0x2000", "factor": 1.5e-27, "offset": null }] }""");

        DcfMigration.Analyze(device.Dcf([("0x2000", "1e22")]), device.Eds(), device.Eds("next.eds"), rules)
            .Create(new EdsDcfStudio.Core.Documents.DeviceDocumentService(), new Dictionary<ParameterAddress, MigrationDecision>())
            .ObjectDictionary.Objects[0x2000].ParameterValue.Should().Be("0.000015");
    }
}
