using System.Net;
using System.Net.Sockets;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>
/// An XDD or XDC is untrusted input: whatever it refers to outside itself, opening it reads no
/// other file and makes no connection (arc42 QS-12).
/// </summary>
public sealed class ExternalEntityTests : IDisposable
{
    private readonly DeviceDocumentService _service = new();
    private readonly string _folder = Directory.CreateTempSubdirectory("studio-entity-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // {0} is the address of something outside the document.
    public static TheoryData<string, string> Documents()
    {
        string[] prologues =
        [
            "<!DOCTYPE root [<!ENTITY outside SYSTEM \"{0}\">]>",
            "<!DOCTYPE root [<!ENTITY % outside SYSTEM \"{0}\"> %outside;]>",
            "<!DOCTYPE root SYSTEM \"{0}\">",
        ];

        var data = new TheoryData<string, string>();
        foreach (string prologue in prologues)
        {
            data.Add("xdd", prologue);
            data.Add("xdc", prologue);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task A_reference_to_a_file_is_malformed_and_the_file_is_not_opened(string extension, string prologue)
    {
        string outside = Path.Join(_folder, "outside.txt");
        await File.WriteAllTextAsync(outside, "secret", TestContext.Current.CancellationToken);

        // Nobody else can open the file now: an attempt would fail as an I/O error, not as malformed XML.
        await using FileStream locked = new(outside, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        string path = await WriteAsync(extension, prologue, new Uri(outside).AbsoluteUri);

        DeviceDocumentException refused = await RefusalOfAsync(path);

        refused.Error.Should().Be(DeviceDocumentError.Malformed);
        Causes(refused).Should().NotContain(e => e is IOException || e is UnauthorizedAccessException);
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task A_reference_to_a_server_is_malformed_and_no_connection_is_made(string extension, string prologue)
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        int port = ((IPEndPoint)server.LocalEndpoint).Port;
        string path = await WriteAsync(extension, prologue, $"http://127.0.0.1:{port}/outside.dtd");

        // A server that never answers would hang the open; the limit turns that into a failure.
        DeviceDocumentException refused = await RefusalOfAsync(path).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        refused.Error.Should().Be(DeviceDocumentError.Malformed);
        server.Pending().Should().BeFalse("nothing connected to the server the document names");

        // An attempt that a proxy took elsewhere would not reach the server, but it would fail with one of these.
        Causes(refused).Should().NotContain(e => e is HttpRequestException || e is SocketException || e is IOException);
    }

    [Theory]
    [InlineData("xdd")]
    [InlineData("xdc")]
    public async Task The_same_document_without_the_reference_opens(string extension)
    {
        string path = await WriteAsync(extension, string.Empty, string.Empty);

        DeviceDocument document = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        document.DeviceInfo.VendorName.Should().Be("Example Vendor");
    }

    // The valid sample with the reference in front of its root and used in its first text, so that
    // nothing but the reference can be the reason for the refusal.
    private async Task<string> WriteAsync(string extension, string prologue, string address)
    {
        string content = await File.ReadAllTextAsync(TestFiles.PathOf("convert-device.xdd"), TestContext.Current.CancellationToken);
        string reference = prologue.Replace("{0}", address, StringComparison.Ordinal);
        int root = content.IndexOf("<co:ISO15745ProfileContainer", StringComparison.Ordinal);
        content = content.Insert(root, reference.Replace("DOCTYPE root", "DOCTYPE co:ISO15745ProfileContainer", StringComparison.Ordinal));
        if (reference.Contains("<!ENTITY outside", StringComparison.Ordinal))
        {
            content = content.Replace("Example Vendor", "&outside;", StringComparison.Ordinal);
            content.Should().Contain("&outside;");
        }

        string path = Path.Join(_folder, "device." + extension);
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
        return path;
    }

    private async Task<DeviceDocumentException> RefusalOfAsync(string path)
    {
        Func<Task> open = () => _service.OpenAsync(path, TestContext.Current.CancellationToken);
        return (await open.Should().ThrowAsync<DeviceDocumentException>()).Which;
    }

    private static IEnumerable<Exception> Causes(Exception exception)
    {
        for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
        {
            yield return cause;
        }
    }
}
