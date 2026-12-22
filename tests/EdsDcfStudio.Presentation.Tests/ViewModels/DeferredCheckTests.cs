using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>An opened file is shown first and checked after that (ADR 0030).</summary>
public sealed class DeferredCheckTests
{
    private const string File = "sample-device.eds";
    private const string FileWithFindings = "sample-sections.eds";

    private static async Task<DocumentViewModel> UncheckedAsync(Harness harness, IDeviceDocumentService documents, string file = File)
    {
        DeviceDocument document = await documents.OpenAsync(Harness.TestFile(file), TestContext.Current.CancellationToken);
        return new DocumentViewModel(document, documents, harness.Localizer, harness.Clipboard, checksLater: true);
    }

    private static string[] Findings(DocumentViewModel document) => [.. document.Issues.Select(i => i.Path + i.Message)];

    [Fact]
    public async Task An_opened_file_is_in_front_before_it_is_checked()
    {
        var documents = new ScriptedDocuments();
        var harness = new Harness(documents: documents);
        var drawn = new TaskCompletionSource();
        harness.Main.ViewUpdated = () => drawn.Task;

        Task open = harness.Main.OpenFilesAsync([Harness.TestFile(File)]);
        while (harness.Main.ActiveDocument is null)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        documents.Validations.Should().Be(0);
        harness.Document.IssueSummary.Should().Be("Checking…");
        harness.Document.Issues.Should().BeEmpty();

        drawn.SetResult();
        await open;

        documents.Validations.Should().Be(1);
        harness.Document.IssueSummary.Should().NotBe("Checking…");
    }

    [Fact]
    public async Task The_later_check_finds_what_the_immediate_one_finds()
    {
        var harness = new Harness();
        var documents = new DeviceDocumentService();
        DocumentViewModel later = await UncheckedAsync(harness, documents, FileWithFindings);
        var immediate = new DocumentViewModel(later.Document, documents, harness.Localizer, harness.Clipboard);

        await later.CheckAsync();

        Findings(later).Should().NotBeEmpty().And.Equal(Findings(immediate));
        later.IssueSummary.Should().Be(immediate.IssueSummary);
    }

    [Fact]
    public async Task An_edit_made_during_the_check_counts()
    {
        var harness = new Harness();
        var documents = new ScriptedDocuments();
        DocumentViewModel document = await UncheckedAsync(harness, documents);
        using var started = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        documents.BeforeValidation = () =>
        {
            documents.BeforeValidation = null;
            started.Set();
            goOn.Wait(TimeSpan.FromSeconds(30));
        };

        Task check = document.CheckAsync();
        started.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).Should().BeTrue();
        document.GoTo(0x1017, null).Should().BeTrue();
        ObjectFieldViewModel name = document.SelectedEntry!.NameField;
        name.BeginEdit();
        name.EditText = "Heartbeat";
        name.Commit().Should().BeTrue();
        IReadOnlyList<ValidationIssueViewModel> afterTheEdit = document.Issues;
        goOn.Set();
        await check;

        document.Issues.Should().BeSameAs(afterTheEdit, "the result of the check is older than the edit");
        document.IssueSummary.Should().NotBe("Checking…");
    }

    [Fact]
    public async Task What_needs_the_findings_does_not_wait_for_the_check()
    {
        var harness = new Harness();
        var documents = new ScriptedDocuments();

        DocumentViewModel reported = await UncheckedAsync(harness, documents, FileWithFindings);
        reported.CreateReport("1.0.0", DateTimeOffset.UnixEpoch);
        reported.Issues.Should().NotBeEmpty();

        DocumentViewModel read = await UncheckedAsync(harness, documents, FileWithFindings);
        read.ShowSource = true;
        read.Issues.Should().NotBeEmpty();

        DocumentViewModel profiled = await UncheckedAsync(harness, documents, FileWithFindings);
        profiled.ShowProfile = true;
        profiled.Issues.Should().NotBeEmpty();

        int validations = documents.Validations;
        await read.CheckAsync();
        documents.Validations.Should().Be(validations, "the document was checked already");
    }

    [Fact]
    public async Task The_summary_of_an_unchecked_document_follows_the_language()
    {
        var harness = new Harness();
        DocumentViewModel document = await UncheckedAsync(harness, new DeviceDocumentService());

        harness.Localizer.SetLanguage("de");
        document.Relocalize();

        document.IssueSummary.Should().Be("Wird geprüft…");
    }
}
