using System.Runtime.Versioning;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Folders;

public sealed class FolderValidatorTests : IDisposable
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 21, 9, 30, 15, TimeSpan.Zero);

    private readonly string _folder = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"), "scanned folder");

    public FolderValidatorTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);

    private string Touch(string relativePath, string content = "")
    {
        string path = Path.Join(_folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private string CopyTestFile(string testFile, string relativePath)
    {
        string path = Path.Join(_folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(TestFiles.PathOf(testFile), path);
        return path;
    }

    // The sample node without vendor and product name: findings of the mandatory-entry rules.
    private string BrokenNode(string relativePath)
    {
        string path = Path.Join(_folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(
            path,
            File.ReadLines(TestFiles.SampleDcf)
                .Where(l => !l.StartsWith("VendorName=", StringComparison.Ordinal) && !l.StartsWith("ProductName=", StringComparison.Ordinal)));
        return path;
    }

    private static async Task<List<FolderFileResult>> RunAsync(FolderValidator validator, FolderListing listing, SourceValidationOptions? options = null, CancellationToken cancellationToken = default)
    {
        List<FolderFileResult> results = [];
        await foreach (FolderFileResult result in validator.ValidateAsync(listing, options, "0.4.0", Stamp, cancellationToken))
        {
            results.Add(result);
        }

        return results;
    }

    [Fact]
    public void The_listing_finds_the_four_extensions_in_any_case_in_subfolders_and_ignores_other_files_in_ordinal_order()
    {
        Touch("z.eds");
        Touch("a.DCF");
        Touch("Sub/m.Xdd");
        Touch("Sub/n.xdc");
        Touch("Sub/deep/p.EdS");
        Touch("B/ä ü.eds");
        Touch("readme.txt");
        Touch("Sub/deep/q.eds.bak");
        Touch("eds");
        Touch("Sub/report.json");

        FolderListing listing = FolderValidator.List(_folder, TestContext.Current.CancellationToken);

        // Ordinal: capitals before small letters, '/' (0x2F) after space and before letters.
        listing.Files.Select(f => f.RelativePath).Should().Equal("B/ä ü.eds", "Sub/deep/p.EdS", "Sub/m.Xdd", "Sub/n.xdc", "a.DCF", "z.eds");
        listing.Files.Should().OnlyContain(f => Path.IsPathRooted(f.FullPath) && File.Exists(f.FullPath));
        listing.Files.Select(f => f.FullPath).Should().Equal(listing.Files.Select(f => Path.Join(_folder, f.RelativePath.Replace('/', Path.DirectorySeparatorChar))));
        listing.FolderPath.Should().Be(_folder);
        listing.SkippedFolders.Should().Be(0);
    }

    [Fact]
    public void An_empty_folder_has_no_files()
        => FolderValidator.List(_folder, TestContext.Current.CancellationToken).Files.Should().BeEmpty();

    [Fact]
    public void A_folder_that_does_not_exist_is_an_error_of_the_call()
    {
        Action act = () => FolderValidator.List(Path.Join(_folder, "missing"), TestContext.Current.CancellationToken);

        act.Should().Throw<DirectoryNotFoundException>();
    }

    [Fact]
    public void A_cancelled_listing_stops()
    {
        Touch("a.eds");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Action act = () => FolderValidator.List(_folder, cancelled.Token);

        act.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void A_link_to_a_folder_is_not_followed_so_a_cycle_cannot_make_the_scan_endless()
    {
        Touch("a.eds");
        Touch("Sub/b.eds");
        try
        {
            // A link that leads back to the scanned folder itself, and one to a sibling folder.
            Directory.CreateSymbolicLink(Path.Join(_folder, "Sub", "loop"), _folder);
            Directory.CreateSymbolicLink(Path.Join(_folder, "again"), Path.Join(_folder, "Sub"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip("This account cannot create symbolic links: " + ex.Message);
        }

        FolderListing listing = FolderValidator.List(_folder, TestContext.Current.CancellationToken);

        listing.Files.Select(f => f.RelativePath).Should().Equal("Sub/b.eds", "a.eds");
        listing.SkippedFolders.Should().Be(2);
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void A_subfolder_that_may_not_be_read_is_counted_and_left_out()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Folder permissions are set with Unix file modes.");
        }

        Touch("a.eds");
        Touch("Locked/hidden.eds");
        string locked = Path.Join(_folder, "Locked");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            if (CanRead(locked))
            {
                Assert.Skip("This account reads every folder (administrator), so none can be made unreadable.");
            }

            FolderListing listing = FolderValidator.List(_folder, TestContext.Current.CancellationToken);

            listing.Files.Select(f => f.RelativePath).Should().Equal("a.eds");
            listing.SkippedFolders.Should().Be(1);
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        static bool CanRead(string folder)
        {
            try
            {
                _ = Directory.EnumerateFileSystemEntries(folder).Any();
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    [Fact]
    public async Task A_malformed_file_is_a_row_with_the_reason()
    {
        CopyTestFile("malformed.xdd", "bad/malformed.xdd");
        var validator = new FolderValidator(new DeviceDocumentService());

        List<FolderFileResult> results = await RunAsync(validator, FolderValidator.List(_folder, TestContext.Current.CancellationToken), cancellationToken: TestContext.Current.CancellationToken);

        FolderFileResult row = results.Should().ContainSingle().Subject;
        row.File.RelativePath.Should().Be("bad/malformed.xdd");
        row.Status.Should().Be(FolderFileStatus.Unreadable);
        row.Report.Should().BeNull();
        row.Failure.Should().Be(DeviceDocumentError.Malformed);
        row.FailureMessage.Should().NotBeNullOrWhiteSpace();
        row.Format.Should().Be(DeviceDescriptionFormat.Xdd);
        row.ErrorCount.Should().Be(0);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_a_row_of_its_own_and_the_next_file_still_runs()
    {
        var validator = new FolderValidator(new DeviceDocumentService());
        string gone = Path.Join(_folder, "gone.eds");
        string good = CopyTestFile("sample-device.eds", "good.eds");
        var listing = new FolderListing(_folder, [new FolderFile(gone, "gone.eds"), new FolderFile(good, "good.eds")], 0);

        List<FolderFileResult> results = await RunAsync(validator, listing, cancellationToken: TestContext.Current.CancellationToken);

        results[0].Status.Should().Be(FolderFileStatus.Unreadable);
        results[0].Failure.Should().Be(DeviceDocumentError.Unreadable);
        results[0].FailureMessage.Should().NotBeNullOrWhiteSpace();
        results[1].Report.Should().NotBeNull();
    }

    [Fact]
    public async Task A_parser_that_fails_in_an_unforeseen_way_does_not_end_the_scan()
    {
        var validator = new FolderValidator(new ThrowingDocumentService(new InvalidOperationException("surprise")));
        string path = Touch("odd.eds", "[FileInfo]\n");

        FolderFileResult result = await validator.CheckFileAsync(new FolderFile(path, "odd.eds"), null, "0.4.0", Stamp, cancellationToken: TestContext.Current.CancellationToken);

        result.Status.Should().Be(FolderFileStatus.Unreadable);
        result.FailureMessage.Should().Be("surprise");
    }

    [Fact]
    public async Task A_cancellation_in_the_parser_is_not_turned_into_a_row()
    {
        var validator = new FolderValidator(new ThrowingDocumentService(new OperationCanceledException()));
        string path = Touch("odd.eds", "[FileInfo]\n");

        Func<Task> act = () => validator.CheckFileAsync(new FolderFile(path, "odd.eds"), null, "0.4.0", Stamp, cancellationToken: TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_file_has_the_findings_the_shared_path_gives_a_document_with_the_same_options(bool all)
    {
        string broken = BrokenNode("broken-node.dcf");
        CopyTestFile("sample-device.eds", "sample-device.eds");
        CopyTestFile("sample-nodeid.dcf", "sample-nodeid.dcf");
        var documents = new DeviceDocumentService();
        var validator = new FolderValidator(documents);
        SourceValidationOptions options = all ? SourceValidationOptions.All : SourceValidationOptions.BaseRules;

        List<FolderFileResult> results = await RunAsync(validator, FolderValidator.List(_folder, TestContext.Current.CancellationToken), options, TestContext.Current.CancellationToken);

        results.Should().HaveCount(3);
        foreach (FolderFileResult result in results)
        {
            DeviceDocument document = await documents.OpenAsync(result.File.FullPath, TestContext.Current.CancellationToken);
            DocumentCheck check = DocumentChecker.Check(document, documents, options);

            result.Report!.Findings.Should().Equal(check.ToReportFindings(), result.File.RelativePath);
            result.Report.ProfileCheckRan.Should().Be(all);
            result.Report.ReaderDiagnosticsRan.Should().Be(all);
        }

        results.Single(r => r.File.FullPath == broken).Status.Should().Be(FolderFileStatus.Errors);
    }

    [Fact]
    public async Task The_totals_add_up_the_files_by_state_and_the_findings()
    {
        BrokenNode("errors/broken-node.dcf");
        CopyTestFile("sample-device.eds", "sample-device.eds");
        CopyTestFile("malformed.xdd", "malformed.xdd");
        var validator = new FolderValidator(new DeviceDocumentService());

        List<FolderFileResult> results = await RunAsync(validator, FolderValidator.List(_folder, TestContext.Current.CancellationToken), cancellationToken: TestContext.Current.CancellationToken);
        FolderTotals totals = FolderTotals.Of(results);

        totals.Files.Should().Be(3);
        totals.UnreadableFiles.Should().Be(1);
        totals.FilesWithErrors.Should().Be(results.Count(r => r.Status == FolderFileStatus.Errors)).And.BeGreaterThanOrEqualTo(1);
        totals.FilesWithErrors.Should().Be(results.Count(r => r.ErrorCount > 0));
        totals.FilesWithWarningsOnly.Should().Be(results.Count(r => r.ErrorCount == 0 && r.WarningCount > 0));
        totals.CleanFiles.Should().Be(results.Count(r => r.Report is { Findings.Count: 0 }));
        (totals.FilesWithErrors + totals.FilesWithWarningsOnly + totals.CleanFiles + totals.UnreadableFiles).Should().Be(3);
        totals.Errors.Should().Be(results.Sum(r => r.Report?.ErrorCount ?? 0));
        totals.Warnings.Should().Be(results.Sum(r => r.Report?.WarningCount ?? 0));
        FolderTotals.Of([]).Should().Be(FolderTotals.None);
    }

    [Fact]
    public async Task Cancelling_ends_the_sequence_after_the_files_that_were_found()
    {
        CopyTestFile("sample-device.eds", "1.eds");
        CopyTestFile("sample-device.eds", "2.eds");
        CopyTestFile("sample-device.eds", "3.eds");
        var validator = new FolderValidator(new DeviceDocumentService());
        FolderListing listing = FolderValidator.List(_folder, TestContext.Current.CancellationToken);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        List<FolderFileResult> found = [];

        Func<Task> act = async () =>
        {
            await foreach (FolderFileResult result in validator.ValidateAsync(listing, null, "0.4.0", Stamp, cancellation.Token))
            {
                found.Add(result);
                await cancellation.CancelAsync();
            }
        };

        await act.Should().ThrowAsync<OperationCanceledException>();
        found.Select(f => f.File.RelativePath).Should().Equal("1.eds");
    }

    [Fact]
    public async Task The_results_come_in_the_order_of_the_listing()
    {
        foreach (string name in new[] { "c.eds", "a.eds", "b/z.eds", "b/y.eds" })
        {
            CopyTestFile("sample-device.eds", name);
        }

        var validator = new FolderValidator(new DeviceDocumentService());

        List<FolderFileResult> results = await RunAsync(validator, await validator.ListAsync(_folder, TestContext.Current.CancellationToken), cancellationToken: TestContext.Current.CancellationToken);

        results.Select(r => r.File.RelativePath).Should().Equal("a.eds", "b/y.eds", "b/z.eds", "c.eds");
    }

    [Fact]
    public void Merging_drops_a_model_finding_the_text_reports_at_the_same_object_with_the_same_code_and_keeps_the_others()
    {
        var map = SourceMap.Parse(File.ReadAllText(TestFiles.SampleEds));
        map.TryGetLines(0x1000, null, out int line, out _).Should().BeTrue();

        IReadOnlyList<DocumentFinding> merged = DocumentFindings.Merge(
            [
                new ValidationIssue("ObjectDictionary.Objects[0x1000]", "same code, same object (model)", "OBJ005", ValidationSeverity.Error),
                new ValidationIssue("ObjectDictionary.Objects[0x1000]", "other code (model)", "OBJ006", ValidationSeverity.Warning),
                new ValidationIssue("ObjectDictionary.Objects[0x1018]", "same code, other object (model)", "OBJ005", ValidationSeverity.Error),
            ],
            [new IniValidationIssue(IniValidationSeverity.Error, "OBJ005", "file.eds", line, "1000", null, null, "same code (text)")],
            map);

        merged.Select(f => f.Message).Should().Equal("same code (text)", "same code, other object (model)", "other code (model)");
        merged[0].Origin.Should().Be(FindingOrigin.Text);
        merged[0].Location.Should().Be("0x1000");
        merged[1].Line.Should().NotBeNull("a model finding gets the first line of its object when the object is in the text");
    }

    [Fact]
    public void Merging_with_a_text_older_than_the_model_keeps_every_finding_of_the_model()
    {
        var map = SourceMap.Parse(File.ReadAllText(TestFiles.SampleEds));
        map.TryGetLines(0x1000, null, out int line, out _).Should().BeTrue();

        IReadOnlyList<DocumentFinding> merged = DocumentFindings.Merge(
            [new ValidationIssue("ObjectDictionary.Objects[0x1000]", "as the model is now", "OBJ005", ValidationSeverity.Error)],
            [new IniValidationIssue(IniValidationSeverity.Error, "OBJ005", "file.eds", line, "1000", null, null, "as the text was")],
            map,
            textIsCurrent: false);

        merged.Select(f => f.Message).Should().BeEquivalentTo("as the text was", "as the model is now");
    }

    private sealed class ThrowingDocumentService(Exception exception) : IDeviceDocumentService
    {
        public Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default) => Task.FromException<DeviceDocument>(exception);

        public DeviceDocument CreateFromTemplate(EdsDcfStudio.Core.Templates.DeviceTemplate template, EdsDcfStudio.Core.Templates.NewDeviceOptions options) => throw new NotSupportedException();

        public DeviceDocument CreateConfiguration(DeviceDocument dataSheet, DcfOptions options) => throw new NotSupportedException();
        public ConversionResult Convert(DeviceDocument source) => throw new NotSupportedException();


        public Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<DeviceDocument?> SaveAsNewFileAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IReadOnlyList<ValidationIssue> Validate(DeviceDocument document) => throw new NotSupportedException();

        public string? GetSourceText(DeviceDocument document) => throw new NotSupportedException();

        public PendingText GetPendingText(DeviceDocument document) => throw new NotSupportedException();

        public DeviceDocument? ReadSavedState(DeviceDocument document) => throw new NotSupportedException();

        public IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null) => throw new NotSupportedException();
    }
}
