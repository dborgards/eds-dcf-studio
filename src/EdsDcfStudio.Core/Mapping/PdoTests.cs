using System.Globalization;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>What an object has to be in the frame of a test case.</summary>
/// <param name="Object">The object, <c>0x6041:00</c>.</param>
/// <param name="Value">Its value, as <see cref="PdoSignal.TryParse"/> reads it.</param>
public sealed record PdoExpectation(string Object, string Value);

/// <summary>A frame with the values that have to come out of it.</summary>
/// <param name="Name">What the test case is called.</param>
/// <param name="Direction">Whether the device receives or sends the PDO.</param>
/// <param name="Number">The number of the PDO.</param>
/// <param name="Frame">The bytes.</param>
/// <param name="Expected">The values, in the order of the frame.</param>
public sealed record PdoTestCase(string Name, PdoDirection Direction, int Number, IReadOnlyList<byte> Frame, IReadOnlyList<PdoExpectation> Expected)
{
    /// <summary>A test case that holds what <paramref name="layout"/> reads out of a frame now.</summary>
    /// <param name="name">What to call it.</param>
    /// <param name="layout">The PDO.</param>
    /// <param name="frame">The bytes. An object behind their end is not part of the test case.</param>
    /// <exception cref="ArgumentException">The frame has the value of no object, so there is nothing to test.</exception>
    public static PdoTestCase Record(string name, PdoLayout layout, IReadOnlyList<byte> frame)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (!layout.HasValueIn(frame))
        {
            throw new ArgumentException("The frame has the value of no object.", nameof(frame));
        }

        return new PdoTestCase(
            name, layout.Pdo.Direction, layout.Pdo.Number, frame,
            [.. layout.Signals.Where(s => !s.IsGap).Select(s => (s.Address, Value: s.Read(frame))).Where(v => v.Value is not null).Select(v => new PdoExpectation(v.Address, v.Value!.Value.ExpectedText))]);
    }

    /// <summary>Reads the frame as <paramref name="document"/> describes it and compares.</summary>
    /// <param name="document">The device description to test.</param>
    public PdoTestResult Run(DeviceDocument document) => Run(PdoLayout.ReadAll(document));

    /// <summary>Reads the frame with one of <paramref name="layouts"/> and compares.</summary>
    /// <param name="layouts">The PDOs of the device description to test.</param>
    public PdoTestResult Run(IReadOnlyList<PdoLayout> layouts)
    {
        ArgumentNullException.ThrowIfNull(layouts);
        if (layouts.FirstOrDefault(l => l.Pdo.Direction == Direction && l.Pdo.Number == Number) is not { } layout)
        {
            return new PdoTestResult(this, IsPdoMissing: true, []);
        }

        Dictionary<string, int> seen = [];
        List<PdoDeviation> deviations = [];
        foreach (PdoExpectation expected in Expected)
        {
            int occurrence = seen.GetValueOrDefault(expected.Object);
            seen[expected.Object] = occurrence + 1;
            PdoSignal? signal = layout.Signals.FirstOrDefault(s => s.Address == expected.Object && s.Occurrence == occurrence);
            PdoValue? actual = signal?.Read(Frame);

            if (actual is not { } value || !Matches(signal!, value, expected.Value))
            {
                deviations.Add(new PdoDeviation(expected, actual?.Text));
            }
        }

        return new PdoTestResult(this, IsPdoMissing: false, deviations);
    }

    private static bool Matches(PdoSignal signal, PdoValue actual, string expected)
    {
        // Keep decimal integers exact even if the new mapping would round them to REAL32 or REAL64.
        if (BigInteger.TryParse(expected, NumberStyles.Integer, CultureInfo.InvariantCulture, out BigInteger integer))
        {
            return actual.EqualsInteger(integer);
        }

        return signal.TryParse(expected, out PdoValue wanted) == PdoValueError.None && wanted.MeansTheSameAs(actual);
    }
}

/// <summary>A value that is not the expected one.</summary>
/// <param name="Expected">What was expected.</param>
/// <param name="Actual">The value; <see langword="null"/> when the PDO no longer carries the object, or the frame ends before it.</param>
public sealed record PdoDeviation(PdoExpectation Expected, string? Actual);

/// <summary>What came of a test case.</summary>
/// <param name="Case">The test case.</param>
/// <param name="IsPdoMissing">Whether the device description has no such PDO, or none with a mapping that can be read.</param>
/// <param name="Deviations">The values that are not the expected ones.</param>
public sealed record PdoTestResult(PdoTestCase Case, bool IsPdoMissing, IReadOnlyList<PdoDeviation> Deviations)
{
    /// <summary>Whether everything came out as expected. Where nothing is expected, nothing was tested.</summary>
    public bool Passed => !IsPdoMissing && Case.Expected.Count > 0 && Deviations.Count == 0;
}

/// <summary>A file that is not one of test cases, or cannot be read as one.</summary>
/// <param name="message">What is wrong with it, in English.</param>
/// <param name="innerException">The cause.</param>
public sealed class PdoTestFileException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// Reads and writes the test cases of a device: a JSON file to be kept beside the device description,
/// in the same repository.
/// </summary>
public static partial class PdoTestFile
{
    /// <summary>What the name of such a file ends with.</summary>
    public const string Extension = ".pdotests.json";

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

        // The file is written anew with every test case. What is not understood would be lost.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    });

    /// <summary>Where the test cases of a device description are looked for: beside it, under its name.</summary>
    /// <param name="devicePath">The path of the device description.</param>
    public static string PathFor(string devicePath) => Path.ChangeExtension(devicePath, null) + Extension;

    /// <summary>Reads test cases.</summary>
    /// <param name="path">The file.</param>
    /// <exception cref="PdoTestFileException">The file cannot be read, or holds something else.</exception>
    public static IReadOnlyList<PdoTestCase> Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PdoTestFileException(ex.Message, ex);
        }
    }

    /// <summary>Reads test cases from the text of a file.</summary>
    /// <param name="text">The text.</param>
    /// <exception cref="PdoTestFileException">The text holds something else.</exception>
    public static IReadOnlyList<PdoTestCase> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            PdoTestFileModel model = JsonSerializer.Deserialize(text, Json.PdoTestFileModel) ?? throw new PdoTestFileException("The file is empty.");
            return model.PdoTests == Version
                ? [.. model.Tests.Select(Read)]
                : throw new PdoTestFileException($"\"pdoTests\" is {model.PdoTests}; this version reads {Version}.");
        }
        catch (JsonException ex)
        {
            throw new PdoTestFileException(ex.Message, ex);
        }
    }

    /// <summary>Writes test cases as the text of a file.</summary>
    /// <param name="cases">The test cases.</param>
    public static string Render(IReadOnlyList<PdoTestCase> cases)
        => JsonSerializer.Serialize(
            new PdoTestFileModel(Version, [.. cases.Select(c => new PdoTestModel(c.Name, NameOf(c.Direction, c.Number), CanFrame.Write(c.Frame), [.. c.Expected.Select(e => new PdoExpectationModel(e.Object, e.Value))]))]),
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

    private static string NameOf(PdoDirection direction, int number)
        => string.Create(CultureInfo.InvariantCulture, $"{(direction == PdoDirection.Receive ? "RPDO" : "TPDO")}{number}");

    private static PdoTestCase Read(PdoTestModel? test)
    {
        if (test is null || test.Expected.Any(e => e is null))
        {
            throw new PdoTestFileException("A test case or an expected value is null.");
        }

        if (test.Expected.Count == 0)
        {
            throw new PdoTestFileException($"The test case \"{test.Name}\" expects no value.");
        }

        Match pdo = PdoName().Match(test.Pdo);
        if (!pdo.Success)
        {
            throw new PdoTestFileException($"\"{test.Pdo}\" is no PDO, such as \"TPDO1\".");
        }

        if (CanFrame.TryParse(test.Frame, out CanFrame? frame) != CanFrameError.None)
        {
            throw new PdoTestFileException($"\"{test.Frame}\" is no frame, such as \"01 02 0A\".");
        }

        return new PdoTestCase(
            test.Name,
            pdo.Groups["direction"].ValueSpan.Equals("R", StringComparison.OrdinalIgnoreCase) ? PdoDirection.Receive : PdoDirection.Transmit,
            int.Parse(pdo.Groups["number"].ValueSpan, CultureInfo.InvariantCulture),
            frame!.Data,
            [.. test.Expected.Select(e => new PdoExpectation(ReadAddress(e.Object), e.Value))]);
    }

    private static string ReadAddress(string text)
    {
        Match match = Address().Match(text);
        return match.Success
            ? $"0x{match.Groups["index"].Value.ToUpperInvariant()}:{match.Groups["sub"].Value.ToUpperInvariant().PadLeft(2, '0')}"
            : throw new PdoTestFileException($"\"{text}\" is no object, such as \"0x6041:00\".");
    }

    [GeneratedRegex(@"^(?<direction>[RT])PDO ?(?<number>[1-9][0-9]{0,2})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PdoName();

    [GeneratedRegex("^0x(?<index>[0-9A-F]{4}):(?<sub>[0-9A-F]{1,2})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Address();
}

internal sealed record PdoTestFileModel(
    [property: JsonRequired] int PdoTests,
    [property: JsonRequired] IReadOnlyList<PdoTestModel> Tests);

internal sealed record PdoTestModel(
    [property: JsonRequired] string Name,
    [property: JsonRequired] string Pdo,
    [property: JsonRequired] string Frame,
    [property: JsonRequired] IReadOnlyList<PdoExpectationModel> Expected);

internal sealed record PdoExpectationModel(
    [property: JsonRequired] string Object,
    [property: JsonRequired] string Value);

[JsonSerializable(typeof(PdoTestFileModel))]
internal sealed partial class PdoTestJsonContext : JsonSerializerContext;
