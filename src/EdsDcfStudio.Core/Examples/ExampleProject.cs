namespace EdsDcfStudio.Core.Examples;

/// <summary>Extract a new working copy each time. Names always come from the built-in list.</summary>
public static class ExampleProject
{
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
        string directory = Directory.CreateTempSubdirectory("edsdcf-example-").FullName;
        return [.. names.Select(name =>
        {
            string path = Path.Combine(directory, name);
            using Stream source = typeof(ExampleProject).Assembly.GetManifestResourceStream("EdsDcfStudio.Core.Examples." + name)
                ?? throw new FileNotFoundException(name);
            using FileStream destination = File.Create(path);
            source.CopyTo(destination);
            return path;
        })];
    }
}
