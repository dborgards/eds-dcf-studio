using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Validation;

/// <summary>
/// Each quick fix on a file that has the problem: it is offered with the values it writes, it removes
/// the finding from a check of what a save would write, taking it back brings the finding back, and
/// the saved file differs from the original in exactly the expected lines.
/// </summary>
public sealed class QuickFixTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new();

    public QuickFixTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private const string Manufacturer = "SupportedObjects=1\n1=0x2000";
    private const string Optional = "SupportedObjects=3\n1=0x1017\n2=0x6000\n3=0x6040";
    private const string Mandatory = "SupportedObjects=3\n1=0x1000\n2=0x1001\n3=0x1018";

    private static string Sample() => File.ReadAllText(TestFiles.SampleEds).ReplaceLineEndings("\n");

    private static string Dcf(string text)
        => text + "\n[DeviceComissioning]\nNodeID=2\nNodeName=n\nBaudrate=250\nNetNumber=0\nNetworkName=x\nCANopenManager=0\n";

    private static string With(string text, params (string Old, string New)[] changes)
    {
        foreach ((string old, string replacement) in changes)
        {
            text.Should().Contain(old);
            text = text.Replace(old, replacement, StringComparison.Ordinal);
        }

        return text;
    }

    private async Task<DeviceDocument> Open(string text, string extension = "eds")
    {
        string path = Path.Join(_directory, $"{Guid.NewGuid():N}.{extension}");
        await File.WriteAllTextAsync(path, text);
        return await _service.OpenAsync(path);
    }

    private IReadOnlyList<DocumentFinding> Findings(DeviceDocument document)
        => DocumentChecker.CheckText(document, _service, _service.GetPendingText(document).Text, SourceValidationOptions.All, ProjectRules.None).Findings;

    private QuickFix? Fix(DeviceDocument document, DocumentFinding finding)
        => QuickFixes.Find(document, finding, _service, SourceValidationOptions.All);

    private QuickFix? FixOf(DeviceDocument document, string code)
        => Fix(document, Findings(document).Single(f => f.Code == code && f.IsFromSource));

    // The lines a save writes that the original lacks, and the other way round, without the stamp of the save.
    private async Task<(List<string> Removed, List<string> Added)> Save(DeviceDocument document, string original)
    {
        string target = Path.Join(_directory, $"saved-{Guid.NewGuid():N}{Path.GetExtension(document.FilePath)}");
        await _service.SaveAsync(document, target);
        string saved = await File.ReadAllTextAsync(target);

        string[] before = Relevant(original);
        string[] after = Relevant(saved);
        int[,] common = new int[before.Length + 1, after.Length + 1];
        for (int i = before.Length - 1; i >= 0; i--)
        {
            for (int j = after.Length - 1; j >= 0; j--)
            {
                common[i, j] = before[i] == after[j] ? common[i + 1, j + 1] + 1 : Math.Max(common[i + 1, j], common[i, j + 1]);
            }
        }

        List<string> removed = [];
        List<string> added = [];
        for (int i = 0, j = 0; i < before.Length || j < after.Length;)
        {
            if (i < before.Length && j < after.Length && before[i] == after[j])
            {
                (i, j) = (i + 1, j + 1);
            }
            else if (j < after.Length && (i == before.Length || common[i, j + 1] >= common[i + 1, j]))
            {
                added.Add(after[j++]);
            }
            else
            {
                removed.Add(before[i++]);
            }
        }

        return (removed, added);

        static string[] Relevant(string text)
            => [.. text.Split('\n').Where(l => !l.StartsWith("Modification", StringComparison.Ordinal) && !l.StartsWith("FileName=", StringComparison.Ordinal))];
    }

    // Offered, effective, exactly reversible; returns the fix with the model left changed.
    private QuickFix ApplyAndCheck(DeviceDocument document, string code)
    {
        DocumentFinding finding = Findings(document).First(f => f.Code == code && f.IsFromSource);
        string untouched = _service.GetPendingText(document).Text!;

        QuickFix fix = Fix(document, finding)!;

        fix.Should().NotBeNull();
        _service.GetPendingText(document).Text.Should().Be(untouched, "trying a fix leaves the document as it was");

        fix.Change.Apply();
        Findings(document).Should().NotContain(f => f.Code == code);

        fix.Change.Revert();
        _service.GetPendingText(document).Text.Should().Be(untouched);
        Findings(document).Should().Contain(f => f.Code == code);

        fix.Change.Apply();
        return fix;
    }

    [Theory]
    [InlineData("eds", "5")]
    [InlineData("eds", "2")]
    [InlineData("dcf", "2")]
    public async Task SubNumber_is_set_to_the_number_of_sub_index_sections(string extension, string stated)
    {
        string text = With(Sample(), ("SubNumber=3", "SubNumber=" + stated));
        text = extension == "dcf" ? Dcf(text) : text;
        DeviceDocument document = await Open(text, extension);

        QuickFix fix = ApplyAndCheck(document, "OBJ006");

        fix.Should().BeEquivalentTo(
            new { Kind = QuickFixKind.SetSubNumber, Index = (ushort)0x1018, Key = "SubNumber", Value = "3" });
        (List<string> removed, List<string> added) = await Save(document, text);
        removed.Should().Equal("SubNumber=" + stated);
        added.Should().Equal("SubNumber=3");
    }

    [Fact]
    public async Task A_fix_keeps_line_endings_and_comments()
    {
        string text = With(Sample(), ("SubNumber=3", "; counted by hand\nSubNumber=4")).ReplaceLineEndings("\r\n");
        DeviceDocument document = await Open(text);

        ApplyAndCheck(document, "OBJ006");

        (List<string> removed, List<string> added) = await Save(document, text);
        removed.Should().Equal("SubNumber=4\r");
        added.Should().Equal("SubNumber=3\r");
    }

    [Theory]
    [InlineData("eds", "DefaultValue=1\n", "DefaultValue", "2")]
    [InlineData("eds", "DefaultValue=0x01\n", "DefaultValue", "0x02")]
    [InlineData("dcf", "DefaultValue=2\nParameterValue=1\n", "ParameterValue", "2")]
    public async Task Sub_index_0_is_set_to_the_highest_sub_index(string extension, string lines, string key, string value)
    {
        string text = With(Sample(), ("DefaultValue=2\n", lines));
        text = extension == "dcf" ? Dcf(text) : text;
        DeviceDocument document = await Open(text, extension);

        QuickFix fix = ApplyAndCheck(document, "OBJ007");

        fix.Should().BeEquivalentTo(
            new { Kind = QuickFixKind.SetHighestSubIndex, Index = (ushort)0x1018, SubIndex = (byte?)0, Key = key, Value = value });
        (List<string> removed, List<string> added) = await Save(document, text);
        removed.Should().ContainSingle().Which.Should().StartWith(key + "=");
        added.Should().Equal($"{key}={value}");
    }

    [Theory]
    [InlineData("eds", "DefaultValue", "0x180+$NODEID", "$NODEID+0x180")]
    [InlineData("eds", "LowLimit", "1 + $NodeID", "$NODEID+1")]
    [InlineData("dcf", "ParameterValue", "16+$NODEID", "$NODEID+16")]
    public async Task A_formula_is_written_with_NODEID_first(string extension, string key, string written, string value)
    {
        string text = With(Sample(), ("DataType=0x0006\nAccessType=rw\nDefaultValue=0\n", $"DataType=0x0006\nAccessType=rw\n{key}={written}\n"));
        text = extension == "dcf" ? Dcf(text) : text;
        DeviceDocument document = await Open(text, extension);

        QuickFix fix = ApplyAndCheck(document, "FRM002");

        fix.Should().BeEquivalentTo(new { Kind = QuickFixKind.PutNodeIdFirst, Index = (ushort)0x1017, Key = key, Value = value });
        (List<string> removed, List<string> added) = await Save(document, text);
        removed.Should().Equal($"{key}={written}");
        added.Should().Equal($"{key}={value}");
    }

    [Fact]
    public async Task A_formula_of_a_sub_object_is_written_with_NODEID_first()
    {
        string text = With(Sample(), ("DefaultValue=0x00000001\n", "DefaultValue=1+$NODEID\n"));
        DeviceDocument document = await Open(text);

        QuickFix fix = ApplyAndCheck(document, "FRM002");

        fix.SubIndex.Should().Be(1);
        (List<string> removed, List<string> added) = await Save(document, text);
        removed.Should().Equal("DefaultValue=1+$NODEID");
        added.Should().Equal("DefaultValue=$NODEID+1");
    }

    [Fact]
    public async Task A_second_entry_of_a_list_is_removed()
    {
        string text = With(Sample(), (Optional, "SupportedObjects=4\n1=0x1017\n2=0x6000\n3=0x6040\n4=0x6000"));
        DeviceDocument document = await Open(text);

        QuickFix fix = ApplyAndCheck(document, "LST004");

        fix.Should().BeEquivalentTo(
            new { Kind = QuickFixKind.RemoveDuplicateEntries, Index = (ushort)0x6000, ObjectList = "OptionalObjects" });
        (List<string> removed, List<string> added) = await Save(document, text);
        removed.Should().Equal("SupportedObjects=4", "4=0x6000");
        added.Should().Equal("SupportedObjects=3");
    }

    [Fact]
    public async Task An_object_in_two_lists_stays_in_the_one_its_index_belongs_in()
    {
        string text = With(Sample(), (Manufacturer, "SupportedObjects=2\n1=0x2000\n2=0x1017"));
        DeviceDocument document = await Open(text);

        QuickFix fix = ApplyAndCheck(document, "LST004");

        fix.ObjectList.Should().Be("OptionalObjects");
        (List<string> removed, List<string> added) = await Save(document, text);
        removed.Should().Equal("SupportedObjects=2", "2=0x1017");
        added.Should().Equal("SupportedObjects=1");
    }

    [Fact]
    public async Task An_object_in_a_wrong_list_is_moved()
    {
        string text = With(
            Sample(),
            (Manufacturer, "SupportedObjects=2\n1=0x2000\n2=0x6040"),
            (Optional, "SupportedObjects=2\n1=0x1017\n2=0x6000"));
        DeviceDocument document = await Open(text);

        QuickFix fix = ApplyAndCheck(document, "LST007");

        fix.Should().BeEquivalentTo(new { Kind = QuickFixKind.MoveToObjectList, Index = (ushort)0x6040, ObjectList = "OptionalObjects" });
        (List<string> removed, List<string> added) = await Save(document, text);
        removed.Should().Equal("SupportedObjects=2", "SupportedObjects=2", "2=0x6040");
        added.Should().Equal("SupportedObjects=3", "3=0x6040", "SupportedObjects=1");
    }

    [Theory]
    [InlineData("eds")]
    [InlineData("dcf")]
    public async Task A_mandatory_object_is_moved_to_MandatoryObjects(string extension)
    {
        string text = With(
            Sample(),
            (Mandatory, "SupportedObjects=2\n1=0x1000\n2=0x1001"),
            (Optional, "SupportedObjects=4\n1=0x1017\n2=0x6000\n3=0x6040\n4=0x1018"));
        text = extension == "dcf" ? Dcf(text) : text;
        DeviceDocument document = await Open(text, extension);

        QuickFix fix = ApplyAndCheck(document, "LST005");

        fix.ObjectList.Should().Be("MandatoryObjects");
        (List<string> removed, List<string> added) = await Save(document, text);
        removed.Should().Equal("SupportedObjects=2", "SupportedObjects=4", "4=0x1018");
        added.Should().Equal("SupportedObjects=3", "3=0x1018", "SupportedObjects=3");
    }

    // Each of these has no single repair, or one that the library cannot write.
    [Theory]
    [InlineData("VAL003", "HighLimit=1000", "HighLimit=-1")]                       // Which of the two is wrong?
    [InlineData("OBJ007", "DefaultValue=2\n", "DefaultValue=4\n")]                 // A description may be missing.
    [InlineData("OBJ006", "SubNumber=3", "SubNumber=x")]                          // The library writes no other value.
    [InlineData("OBJ006", "SubNumber=3", "SubNumber=0")]
    [InlineData("LST001", "SupportedObjects=1\n", "SupportedObjects=2\n")]         // The model has no count.
    [InlineData("LST002", "SupportedObjects=1\n1=0x2000", "SupportedObjects=2\n1=0x2000\n2=0x2001")] // Remove the entry, or describe the object?
    [InlineData("LST003", "SupportedObjects=1\n1=0x2000", "SupportedObjects=0")]   // The model lacks the object.
    [InlineData("VAL006", "DataType=0x0003", "DataType=0x0009")]                   // Limits or data type?
    [InlineData("OBJ005", "AccessType=rww\nDefaultValue=0", "AccessType=readwrite\nDefaultValue=0")]
    public async Task A_finding_without_one_obvious_repair_offers_none(string code, string old, string replacement)
    {
        DeviceDocument document = await Open(With(Sample(), (old, replacement)));
        DocumentFinding[] found = [.. Findings(document).Where(f => f.Code == code)];

        found.Should().NotBeEmpty();
        found.Select(f => Fix(document, f)).Should().AllSatisfy(f => f.Should().BeNull());
    }

    [Fact]
    public async Task A_count_above_the_sections_needs_sub_index_0_to_agree()
    {
        DeviceDocument document = await Open(With(Sample(), ("SubNumber=3", "SubNumber=5"), ("DefaultValue=2\n", "DefaultValue=4\n")));

        FixOf(document, "OBJ006").Should().BeNull("sub-index 0 also says that there is more than the file describes");
    }

    [Fact]
    public async Task An_object_in_MandatoryObjects_and_in_its_own_list_keeps_both()
    {
        DeviceDocument document = await Open(With(Sample(), (Mandatory, "SupportedObjects=4\n1=0x1000\n2=0x1001\n3=0x1018\n4=0x2000")));

        FixOf(document, "LST004").Should().BeNull("[MandatoryObjects] may list any object");
    }

    [Fact]
    public async Task A_finding_of_the_model_offers_none()
    {
        DeviceDocument document = await Open(With(Sample(), (Manufacturer, "SupportedObjects=2\n1=0x2000\n2=0x1017")));
        DocumentFinding[] model = [.. Findings(document).Where(f => !f.IsFromSource)];

        model.Should().NotBeEmpty();
        model.Select(f => Fix(document, f)).Should().AllSatisfy(f => f.Should().BeNull());
    }

    [Theory]
    [InlineData(true)]  // The library refuses to produce the text.
    [InlineData(false)] // The text keeps saying what it said, so the finding stays.
    public async Task A_fix_is_offered_only_when_a_trial_removes_the_finding(bool unwritable)
    {
        DeviceDocument document = await Open(With(Sample(), ("SubNumber=3", "SubNumber=5")));
        DocumentFinding finding = Findings(document).Single(f => f.Code == "OBJ006");
        var service = new StuckService(_service, unwritable ? new PendingText(null, DeviceDocumentError.Unwritable) : new PendingText(document.SourceText));

        QuickFixes.Find(document, finding, service).Should().BeNull();

        document.ObjectDictionary.Objects[0x1018].SubNumber.Should().Be(5, "the trial is taken back");
        Fix(document, finding).Should().NotBeNull();
    }

    // Writes always the same pending text, whatever the model says.
    private sealed class StuckService(IDeviceDocumentService real, PendingText pending) : IDeviceDocumentService
    {
        public Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default)
            => real.OpenAsync(filePath, cancellationToken);

        public DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options) => real.CreateFromTemplate(template, options);

        public DeviceDocument CreateConfiguration(DeviceDocument dataSheet, DcfOptions options) => real.CreateConfiguration(dataSheet, options);
        public ConversionResult Convert(DeviceDocument source) => real.Convert(source);


        public Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default)
            => real.SaveAsync(document, filePath, cancellationToken);

        public Task<DeviceDocument?> SaveAsNewFileAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default)
            => real.SaveAsNewFileAsync(document, filePath, cancellationToken);

        public IReadOnlyList<ValidationIssue> Validate(DeviceDocument document) => real.Validate(document);

        public string? GetSourceText(DeviceDocument document) => real.GetSourceText(document);

        public PendingText GetPendingText(DeviceDocument document) => pending;

        public DeviceDocument? ReadSavedState(DeviceDocument document) => real.ReadSavedState(document);

        public IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null)
            => real.ValidateSource(document, sourceText, options);
    }
}
