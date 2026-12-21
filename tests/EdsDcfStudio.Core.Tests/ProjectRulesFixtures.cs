using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests;

/// <summary>A temporary folder tree for tests of the project configuration; removed with the object.</summary>
internal sealed class TempProject : IDisposable
{
    private readonly string _parent = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public TempProject()
    {
        Root = Path.Join(_parent, "project");
        Directory.CreateDirectory(Root);
    }

    /// <summary>The root of the tree; nothing above it is looked at by the tests.</summary>
    public string Root { get; }

    public string PathOf(string relativePath) => Path.Join(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    public string Write(string relativePath, string content)
    {
        string path = PathOf(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>The sample DCF without vendor and product name: two MND002 warnings of the text validator.</summary>
    public string BrokenNode(string relativePath)
        => Write(
            relativePath,
            string.Join('\n', File.ReadLines(TestFiles.SampleDcf)
                .Where(l => !l.StartsWith("VendorName=", StringComparison.Ordinal) && !l.StartsWith("ProductName=", StringComparison.Ordinal))));

    public string Config(string relativeDirectory, string json)
        => Write(relativeDirectory.Length == 0 ? CanOpenValidationConfiguration.DefaultFileName : $"{relativeDirectory}/{CanOpenValidationConfiguration.DefaultFileName}", json);

    public void Dispose() => Directory.Delete(_parent, recursive: true);
}

/// <summary>The real lookup and reader, counting how often each is used.</summary>
internal sealed class CountingLoader : IProjectRulesLoader
{
    private readonly LibraryProjectRulesLoader _inner = new();
    private int _finds;
    private int _loads;

    public int Finds => _finds;

    public int Loads => _loads;

    public string? FindFile(string deviceFilePath)
    {
        Interlocked.Increment(ref _finds);
        return _inner.FindFile(deviceFilePath);
    }

    public CanOpenValidationConfiguration LoadFile(string path)
    {
        Interlocked.Increment(ref _loads);
        return _inner.LoadFile(path);
    }
}

/// <summary>
/// A loader that finds one configuration file that need not exist and reads it from text, or
/// fails the way a file system does. For reports, where the files are not the point.
/// </summary>
internal sealed class FixedLoader(string configurationPath, string? json = null, Exception? failure = null) : IProjectRulesLoader
{
    public string? FindFile(string deviceFilePath) => configurationPath;

    public CanOpenValidationConfiguration LoadFile(string path)
        => failure is not null
            ? throw failure
            : CanOpenValidationConfiguration.Parse(json ?? "{}", Path.GetDirectoryName(path)!);
}
