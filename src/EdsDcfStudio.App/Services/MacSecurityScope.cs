using System.Runtime.InteropServices;
using System.Text;
using EdsDcfStudio.Core.Files;

namespace EdsDcfStudio.App.Services;

/// <summary>
/// The macOS App Sandbox: security-scoped bookmarks from Core Foundation, and Foundation's folder for
/// replacing a file. Called directly, because Avalonia ties its bookmarks to storage items, while the
/// application works with paths.
/// </summary>
internal sealed class MacSecurityScope : ISecurityScope
{
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string ObjectiveC = "/usr/lib/libobjc.dylib";

    private const nuint CreateWithSecurityScope = 1 << 11;
    private const nuint ResolveWithSecurityScope = 1 << 10;
    private const nuint ResolveWithoutMounting = 1 << 9;
    private const nuint ResolveWithoutUI = 1 << 8;
    private const nuint ItemReplacementDirectory = 99;
    private const nuint UserDomain = 1;
    private const int LongestPath = 4096;

    /// <summary><see langword="true"/> when this process runs in the App Sandbox.</summary>
    public static bool IsSandboxed
        => OperatingSystem.IsMacOS() && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("APP_SANDBOX_CONTAINER_ID"));

    /// <inheritdoc />
    public byte[]? CreateBookmark(string path)
    {
        nint url = UrlOf(path);
        if (url == 0)
        {
            return null;
        }

        try
        {
            nint data = CFURLCreateBookmarkData(0, url, CreateWithSecurityScope, 0, 0, 0);
            if (data == 0)
            {
                return null;
            }

            var bookmark = new byte[CFDataGetLength(data)];
            Marshal.Copy(CFDataGetBytePtr(data), bookmark, 0, bookmark.Length);
            CFRelease(data);
            return bookmark;
        }
        finally
        {
            CFRelease(url);
        }
    }

    /// <inheritdoc />
    public bool Open(byte[] bookmark)
    {
        nint data = CFDataCreate(0, bookmark, bookmark.Length);
        nint url = CFURLCreateByResolvingBookmarkData(
            0, data, ResolveWithSecurityScope | ResolveWithoutUI | ResolveWithoutMounting, 0, 0, out _, 0);
        CFRelease(data);
        if (url == 0)
        {
            return false;
        }

        // Never stopped: the access lasts as long as the process.
        bool opened = CFURLStartAccessingSecurityScopedResource(url) != 0;
        CFRelease(url);
        return opened;
    }

    /// <inheritdoc />
    public bool CanList(string folder)
    {
        try
        {
            _ = Directory.EnumerateFileSystemEntries(folder).Any();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public string? CreateReplacementFolder(string targetPath)
    {
        nint url = UrlOf(targetPath);
        if (url == 0)
        {
            return null;
        }

        nint pool = objc_autoreleasePoolPush();
        try
        {
            nint manager = Send(objc_getClass("NSFileManager"), sel_registerName("defaultManager"));
            nint folder = SendForUrl(
                manager, sel_registerName("URLForDirectory:inDomain:appropriateForURL:create:error:"), ItemReplacementDirectory, UserDomain, url, 1, 0);
            var path = new byte[LongestPath];
            return folder != 0 && CFURLGetFileSystemRepresentation(folder, 1, path, path.Length) != 0
                ? Encoding.UTF8.GetString(path, 0, Array.IndexOf(path, (byte)0))
                : null;
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
            CFRelease(url);
        }
    }

    private static nint UrlOf(string path)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(path);
        return CFURLCreateFromFileSystemRepresentation(0, bytes, bytes.Length, Directory.Exists(path) ? (byte)1 : (byte)0);
    }

    [DllImport(CoreFoundation)]
    private static extern nint CFURLCreateFromFileSystemRepresentation(nint allocator, byte[] buffer, nint length, byte isDirectory);

    [DllImport(CoreFoundation)]
    private static extern byte CFURLGetFileSystemRepresentation(nint url, byte resolveAgainstBase, byte[] buffer, nint length);

    [DllImport(CoreFoundation)]
    private static extern nint CFURLCreateBookmarkData(nint allocator, nint url, nuint options, nint properties, nint relativeTo, nint error);

    [DllImport(CoreFoundation)]
    private static extern nint CFURLCreateByResolvingBookmarkData(
        nint allocator, nint bookmark, nuint options, nint relativeTo, nint properties, out byte isStale, nint error);

    [DllImport(CoreFoundation)]
    private static extern byte CFURLStartAccessingSecurityScopedResource(nint url);

    [DllImport(CoreFoundation)]
    private static extern nint CFDataCreate(nint allocator, byte[] bytes, nint length);

    [DllImport(CoreFoundation)]
    private static extern nint CFDataGetLength(nint data);

    [DllImport(CoreFoundation)]
    private static extern nint CFDataGetBytePtr(nint data);

    [DllImport(CoreFoundation)]
    private static extern void CFRelease(nint reference);

    [DllImport(ObjectiveC)]
    private static extern nint objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjectiveC)]
    private static extern nint sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjectiveC)]
    private static extern nint objc_autoreleasePoolPush();

    [DllImport(ObjectiveC)]
    private static extern void objc_autoreleasePoolPop(nint pool);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint receiver, nint selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint SendForUrl(nint receiver, nint selector, nuint directory, nuint domain, nint url, byte create, nint error);
}
