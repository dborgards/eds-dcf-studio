namespace EdsDcfStudio.Core.Tests;

/// <summary>Paths of the files under <c>TestData</c>, which are copied next to the test assembly.</summary>
internal static class TestFiles
{
    public static string SampleEds => PathOf("sample-device.eds");

    public static string SampleDcf => PathOf("sample-node.dcf");

    public static string MalformedXdd => PathOf("malformed.xdd");

    public static string PathOf(string fileName) => Path.Combine(AppContext.BaseDirectory, "TestData", fileName);
}
