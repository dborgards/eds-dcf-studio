using System.Xml.Linq;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.App.Tests;

/// <summary>
/// The Microsoft Store package is built on Windows only, in CI, and a wrong manifest costs a
/// round trip there. These tests read the manifest template (<c>eng/msix/AppxManifest.xml</c>) on
/// every platform and check what can be checked without <c>makeappx.exe</c>: identity, languages,
/// extensions and that every image the manifest names exists. The version rule and the image sizes
/// are checked by <c>eng/verify-msix.mjs</c>.
/// </summary>
public sealed class StorePackageManifestTests
{
    private static readonly XNamespace Foundation = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
    private static readonly XNamespace Uap = "http://schemas.microsoft.com/appx/manifest/uap/windows10";
    private static readonly XNamespace Uap5 = "http://schemas.microsoft.com/appx/manifest/uap/windows10/5";
    private static readonly XNamespace Rescap = "http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities";

    private static readonly string MsixDirectory = Path.Join(RepositoryRoot(), "eng", "msix");

    private static XElement Package => XDocument.Load(Path.Join(MsixDirectory, "AppxManifest.xml")).Root!;

    private static XElement Application => Package.Element(Foundation + "Applications")!.Elements(Foundation + "Application").Single();

    [Fact]
    public void The_manifest_declares_the_namespaces_it_uses_and_ignores_the_ones_the_system_does_not_need()
    {
        XElement package = Package;

        package.Name.Should().Be(Foundation + "Package");
        package.GetNamespaceOfPrefix("uap")!.Should().Be(Uap);
        package.GetNamespaceOfPrefix("uap5")!.Should().Be(Uap5);
        package.GetNamespaceOfPrefix("rescap")!.Should().Be(Rescap);
        package.Attribute("IgnorableNamespaces")!.Value.Split(' ').Should().BeEquivalentTo("uap", "uap5", "rescap");
    }

    [Fact]
    public void The_manifest_has_the_identity_from_Partner_Center()
    {
        XElement identity = Package.Element(Foundation + "Identity")!;

        identity.Attribute("Name")!.Value.Should().Be("borgards.biz.EdsDcfStudio");
        identity.Attribute("Publisher")!.Value.Should().Be("CN=997C7644-0C9A-4EF7-8665-453A2908D707");
        identity.Attribute("Version")!.Value.Should().Be("{{PackageVersion}}");
        identity.Attribute("ProcessorArchitecture")!.Value.Should().Be("{{ProcessorArchitecture}}");

        XElement properties = Package.Element(Foundation + "Properties")!;
        properties.Element(Foundation + "DisplayName")!.Value.Should().Be("EdsDcf Studio");
        properties.Element(Foundation + "PublisherDisplayName")!.Value.Should().Be("borgards.biz");
    }

    [Fact]
    public void The_elements_of_the_package_are_in_the_order_of_the_schema()
        => Package.Elements().Select(e => e.Name.LocalName).Should().Equal("Identity", "Properties", "Dependencies", "Resources", "Applications", "Capabilities");

    [Fact]
    public void The_manifest_targets_desktop_windows_10_from_2004()
    {
        XElement family = Package.Element(Foundation + "Dependencies")!.Element(Foundation + "TargetDeviceFamily")!;

        family.Attribute("Name")!.Value.Should().Be("Windows.Desktop");
        family.Attribute("MinVersion")!.Value.Should().Be("10.0.19041.0");
        family.Attribute("MaxVersionTested")!.Value.Should().Be("10.0.26100.0");
    }

    [Fact]
    public void The_resource_languages_are_the_languages_the_application_ships_english_first()
    {
        string[] declared = [.. Package.Element(Foundation + "Resources")!.Elements(Foundation + "Resource").Select(r => r.Attribute("Language")!.Value)];

        declared.Should().OnlyContain(language => language == language.ToLowerInvariant());
        declared.Select(PrimaryLanguage).Should().Equal(AppLanguages.All.Select(l => l.Tag.ToLowerInvariant()));
        declared[0].Should().Be("en-us");
    }

    // de-de -> de, zh-hans -> zh-hans: the application names a region-less language by its tag.
    private static string PrimaryLanguage(string manifestLanguage)
        => manifestLanguage.Split('-') is [var language, { Length: 2 }] ? language : manifestLanguage;

    [Fact]
    public void The_application_is_a_full_trust_desktop_application_started_from_the_executable()
    {
        Application.Attribute("Id")!.Value.Should().Be("EdsDcfStudio");
        Application.Attribute("Executable")!.Value.Should().Be("EdsDcfStudio.exe");
        Application.Attribute("EntryPoint")!.Value.Should().Be("Windows.FullTrustApplication");

        Package.Element(Foundation + "Capabilities")!.Elements().Select(c => (c.Name, (string?)c.Attribute("Name")))
            .Should().Equal([(Rescap + "Capability", "runFullTrust")]);
    }

    [Fact]
    public void The_visual_elements_come_before_the_extensions()
        => Application.Elements().Select(e => e.Name).Should().Equal(Uap + "VisualElements", Foundation + "Extensions");

    [Fact]
    public void The_file_types_of_the_application_are_associated_each_with_a_lower_case_name_and_a_display_name()
    {
        var associations = Application.Element(Foundation + "Extensions")!
            .Elements(Uap + "Extension")
            .Where(e => (string?)e.Attribute("Category") == "windows.fileTypeAssociation")
            .Select(e => e.Element(Uap + "FileTypeAssociation")!)
            .ToList();

        associations.Select(a => a.Attribute("Name")!.Value).Should().Equal("eds", "dcf", "xdd", "xdc");
        foreach (XElement association in associations)
        {
            string name = association.Attribute("Name")!.Value;
            association.Element(Uap + "SupportedFileTypes")!.Elements(Uap + "FileType").Select(t => t.Value).Should().Equal($".{name}");
            association.Element(Uap + "DisplayName")!.Value.Should().NotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void The_package_brings_the_execution_alias_edsdcf_studio()
    {
        XElement extension = Application.Element(Foundation + "Extensions")!.Elements(Uap5 + "Extension").Single();

        extension.Attribute("Category")!.Value.Should().Be("windows.appExecutionAlias");
        extension.Attribute("Executable")!.Value.Should().Be("EdsDcfStudio.exe");
        extension.Attribute("EntryPoint")!.Value.Should().Be("Windows.FullTrustApplication");
        extension.Element(Uap5 + "AppExecutionAlias")!.Elements(Uap5 + "ExecutionAlias").Select(a => a.Attribute("Alias")!.Value)
            .Should().Equal("edsdcf-studio.exe");
    }

    [Fact]
    public void Every_image_the_manifest_names_exists()
    {
        string[] images = [.. Package.DescendantsAndSelf()
            .SelectMany(e => e.Attributes().Select(a => a.Value).Concat(e.HasElements ? [] : [e.Value]))
            .Where(value => value.StartsWith(@"Assets\", StringComparison.Ordinal))];

        images.Should().Contain([@"Assets\StoreLogo.png", @"Assets\Square150x150Logo.png", @"Assets\Square44x44Logo.png"]);
        foreach (string image in images)
        {
            File.Exists(Path.Join(MsixDirectory, image.Replace('\\', Path.DirectorySeparatorChar))).Should().BeTrue($"the manifest names {image}");
        }
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Join(directory.FullName, "EdsDcfStudio.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("EdsDcfStudio.slnx was not found above the test assembly.");
    }
}
