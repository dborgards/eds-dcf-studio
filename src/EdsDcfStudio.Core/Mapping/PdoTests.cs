using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>A file that is not one of test cases, or cannot be read as one.</summary>
/// <param name="message">What is wrong with it, in English.</param>
/// <param name="innerException">The cause.</param>
public sealed class PdoTestFileException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// Reads and writes the test cases of a device: a JSON file to be kept beside the device description,
/// in the same repository. EdsDcfNet knows the format and runs the test cases, as <c>edsdcf-check
/// pdo-test</c> does (<see cref="CanOpenPdoTests"/>); writing them is the studio's part.
/// </summary>
public static class PdoTestFile
{
    /// <summary>What the name of such a file ends with.</summary>
    public const string Extension = CanOpenPdoTests.FileExtension;

    private const int Version = 1;

    // One change at a time: a second one that read the file before the first was written would undo it.
    private static readonly SemaphoreSlim Changing = new(1, 1);

    private static readonly PdoTestJsonContext Json = new(new JsonSerializerOptions
    {
        WriteIndented = true,
        NewLine = "\n",
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,

        // Names are written as they are typed; the file is no web page.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>Where the test cases of a device description are looked for: beside it, under its name.</summary>
    /// <param name="devicePath">The path of the device description.</param>
    public static string PathFor(string devicePath) => CanOpenPdoTests.PathFor(devicePath);

    /// <summary>Reads test cases.</summary>
    /// <param name="path">The file.</param>
    /// <exception cref="PdoTestFileException">The file cannot be read, or holds something else.</exception>
    public static IReadOnlyList<PdoTestCase> Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            return CanOpenPdoTests.LoadFile(path);
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            throw new PdoTestFileException(ex.Message, ex);
        }
    }

    /// <summary>Reads the frame of each test case as <paramref name="document"/> describes it now, and compares.</summary>
    /// <param name="document">The device description to test.</param>
    /// <param name="cases">The test cases.</param>
    public static IReadOnlyList<PdoTestResult> Run(DeviceDocument document, IReadOnlyList<PdoTestCase> cases)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.DataSheet is { } sheet ? CanOpenPdoTests.Run(sheet, cases) : CanOpenPdoTests.Run(document.Configuration!, cases);
    }

    /// <summary>Writes test cases as the text of a file.</summary>
    /// <param name="cases">The test cases.</param>
    public static string Render(IReadOnlyList<PdoTestCase> cases)
        => JsonSerializer.Serialize(
            new PdoTestFileModel(Version, [.. cases.Select(c => new PdoTestModel(c.Name, c.PdoName, CanFrame.Write(c.Frame), [.. c.Expected.Select(e => new PdoExpectationModel(e.Address, e.Value))]))]),
            Json.PdoTestFileModel) + "\n";

    /// <summary>
    /// Changes the test cases of a file. It is read again right before, so that what someone else
    /// added to it meanwhile is kept.
    /// </summary>
    /// <param name="path">The file; one that does not exist yet starts empty.</param>
    /// <param name="change">Gives the test cases to write for those the file has.</param>
    /// <returns>The test cases the file has now.</returns>
    /// <exception cref="PdoTestFileException">The file cannot be read or written, or holds something else.</exception>
    public static async Task<IReadOnlyList<PdoTestCase>> ChangeAsync(string path, Func<IReadOnlyList<PdoTestCase>, IReadOnlyList<PdoTestCase>> change)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(change);
        await Changing.WaitAsync().ConfigureAwait(false);
        try
        {
            IReadOnlyList<PdoTestCase> cases = change(File.Exists(path) ? Read(path) : []);
            await ReportFile.WriteAsync(path, Render(cases)).ConfigureAwait(false);
            return cases;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PdoTestFileException(ex.Message, ex);
        }
        finally
        {
            Changing.Release();
        }
    }
}

internal sealed record PdoTestFileModel(
    int PdoTests,
    IReadOnlyList<PdoTestModel> Tests);

internal sealed record PdoTestModel(
    string Name,
    string Pdo,
    string Frame,
    IReadOnlyList<PdoExpectationModel> Expected);

internal sealed record PdoExpectationModel(
    string Object,
    string Value);

[JsonSerializable(typeof(PdoTestFileModel))]
internal sealed partial class PdoTestJsonContext : JsonSerializerContext;
