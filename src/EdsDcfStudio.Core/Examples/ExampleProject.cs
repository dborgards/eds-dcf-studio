using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Examples;

/// <summary>Extract a new working copy each time. Names always come from the built-in list.</summary>
public static class ExampleProject
{
    private const string FolderPrefix = "edsdcf-example-";

    /// <summary>Whether the file is one of these copies: it lies in a temporary folder that the system empties.</summary>
    /// <param name="filePath">The path of the file; <see langword="null"/> is none.</param>
    public static bool IsExample(string? filePath)
        => Path.GetDirectoryName(filePath) is { } folder
            && Path.GetFileName(folder).StartsWith(FolderPrefix, StringComparison.Ordinal)
            && Path.GetDirectoryName(folder) is { } parent
            && FilePaths.AreSameFile(parent, Path.TrimEndingDirectorySeparator(Path.GetTempPath()));

    /// <summary>Writes the files of an example into a temporary folder of their own.</summary>
    /// <param name="example">The name of the example.</param>
    /// <returns>The paths of the files.</returns>
    public static string[] Create(string example)
    {
        string[] names = example switch
        {
            "Invalid" => ["identity-error.eds"],
            "Drive" => ["pdo-drive.eds"],
            "Valve" => ["flow-valve.eds"],
            "Compare" => ["valve-1.0.eds", "valve-2.0.eds"],
            "Network" => ["node-5.dcf", "node-7.dcf"],
            "Safety" => ["safety-encoder.eds"],
            "Migrate" => ["machine-4711.dcf", "valve-1.0.eds", "valve-2.0.eds"],
            _ => throw new ArgumentOutOfRangeException(nameof(example)),
        };
        string directory = Directory.CreateTempSubdirectory(FolderPrefix).FullName;
        return [.. names.Select(name =>
        {
            string path = Path.Join(directory, name);
            using Stream source = typeof(ExampleProject).Assembly.GetManifestResourceStream("EdsDcfStudio.Core.Examples." + name)
                ?? throw new FileNotFoundException(name);
            using FileStream destination = File.Create(path);
            source.CopyTo(destination);
            return path;
        })];
    }
}
