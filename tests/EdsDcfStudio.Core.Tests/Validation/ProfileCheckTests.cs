using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Validation;

/// <summary>The profile rules on XDD and XDC files, which find what they find in the EDS or DCF of the same device.</summary>
public sealed class ProfileCheckTests
{
    private static readonly SourceValidationOptions ProfileOnly = new(CheckProfile: true);

    private readonly DeviceDocumentService _service = new();

    public static TheoryData<string> ProfileTemplates => [.. DeviceTemplates.All.Where(t => t.DeviceProfile is not null).Select(t => t.Id)];

    // A device of the profile that breaks it: an object is missing, others have another data type or access.
    private static ElectronicDataSheet Broken(string id)
    {
        ElectronicDataSheet sheet = DeviceTemplates.All.Single(t => t.Id == id).ReadDocument().DataSheet!;
        ushort[] own = [.. sheet.ObjectDictionary.Objects.Keys.Where(k => k >= 0x6000).Order()];
        for (int i = 0; i < own.Length; i++)
        {
            CanOpenObject item = sheet.ObjectDictionary.Objects[own[i]];
            switch (i % 3)
            {
                case 0:
                    sheet.ObjectDictionary.Objects.Remove(own[i]);
                    sheet.ObjectDictionary.OptionalObjects.Remove(own[i]);
                    break;
                case 1:
                    item.DataType = 0x0002;
                    break;
                default:
                    item.AccessType = AccessType.Constant;
                    break;
            }
        }

        return sheet;
    }

    private static DeviceDocument Xdd(ElectronicDataSheet sheet) => Read("device.xdd", CanOpenFile.Xdd.WriteToString(sheet), DeviceDescriptionFormat.Xdd);

    private static DeviceDocument Read(string name, string text, DeviceDescriptionFormat format)
        => FormatConversion.Read(text, name, format);

    private DocumentCheck Check(DeviceDocument document, SourceValidationOptions? options = null)
        => DocumentChecker.CheckText(document, _service, _service.GetPendingText(document).Text, options ?? ProfileOnly, ProjectRules.None);

    private DocumentFinding[] ProfileFindings(DeviceDocument document)
        => [.. Check(document).Findings.Where(f => f.Origin == FindingOrigin.Profile)];

    private static IEnumerable<object> WithoutLine(IEnumerable<DocumentFinding> findings)
        => findings.Select(f => (object)(f.Code, f.IsError, f.ObjectIndex, f.SubIndex, f.Location, f.Message));

    [Theory]
    [MemberData(nameof(ProfileTemplates))]
    public void An_XDD_has_the_profile_findings_and_objects_of_its_EDS(string id)
    {
        ElectronicDataSheet sheet = Broken(id);
        DeviceDocument eds = Read("device.eds", CanOpenFile.Eds.WriteToString(sheet), DeviceDescriptionFormat.Eds);
        DeviceDocument xdd = Xdd(sheet);

        DocumentFinding[] findings = ProfileFindings(xdd);

        WithoutLine(findings).Should().BeEquivalentTo(WithoutLine(ProfileFindings(eds)));
        string[] lines = SourceMap.SplitLines(_service.GetPendingText(xdd).Text!);
        findings.Should().OnlyContain(f => lines[f.Line!.Value - 1].Contains($"index=\"{f.ObjectIndex:X4}\"", StringComparison.Ordinal), "the line is that of the object in the XDD");
        ProfileObjects.Read(xdd, _service.GetPendingText(xdd).Text)!.Objects
            .Should().BeEquivalentTo(ProfileObjects.Read(eds, _service.GetPendingText(eds).Text)!.Objects);
    }

    [Fact]
    public void An_XDC_is_read_as_a_DCF()
    {
        DeviceConfigurationFile configuration = CanOpenFile.Eds.ConvertToDcf(Broken("cia402"), 5, DateTime.UnixEpoch, 500, "Drive");
        DeviceDocument dcf = Read("node.dcf", CanOpenFile.Dcf.WriteToString(configuration), DeviceDescriptionFormat.Dcf);
        DeviceDocument xdc = Read("node.xdc", CanOpenFile.Xdc.WriteToString(configuration), DeviceDescriptionFormat.Xdc);

        ProfileFindings(xdc).Should().NotBeEmpty();
        WithoutLine(ProfileFindings(xdc)).Should().BeEquivalentTo(WithoutLine(ProfileFindings(dcf)));
    }

    [Fact]
    public void Only_the_profile_check_adds_findings_and_only_when_asked_for()
    {
        DeviceDocument xdd = Xdd(Broken("cia402"));

        DocumentCheck without = Check(xdd, SourceValidationOptions.BaseRules);
        without.Findings.Should().NotContain(f => f.Origin == FindingOrigin.Profile);
        without.Analysis.Profile.Should().Be(402);
        DocumentAnalysis.Of(xdd, _service).XmlFindings.Should().BeEmpty();

        DocumentCheck all = Check(xdd, SourceValidationOptions.All);
        all.Findings.Where(f => f.Origin != FindingOrigin.Profile).Should().Equal(without.Findings);
        all.Findings.Should().Contain(f => f.Code == "PRF001").And.Contain(f => f.Code == "PRF002");
    }

    [Theory]
    [InlineData("$NODEID+0x790", "COB001", true)]
    [InlineData("$NODEID+0x600", "COB002", false)]
    [InlineData("$NODEID+0x180", "COB003", false)]
    public void A_CAN_ID_that_does_not_work_is_a_finding_in_an_XDD_as_in_its_EDS(string cobId, string code, bool isError)
    {
        ElectronicDataSheet sheet = DeviceTemplates.All.Single(t => t.Id == "cia406").ReadDocument().DataSheet!;
        sheet.ObjectDictionary.Objects[0x1801].SubObjects[1].DefaultValue = cobId;
        DeviceDocument eds = Read("device.eds", CanOpenFile.Eds.WriteToString(sheet), DeviceDescriptionFormat.Eds);
        DeviceDocument xdd = Xdd(sheet);

        DocumentFinding finding = Check(xdd, SourceValidationOptions.BaseRules).Findings.Should().ContainSingle(f => f.Code == code).Subject;

        (finding.IsError, finding.Location).Should().Be((isError, "0x1801:01"));
        SourceMap.SplitLines(_service.GetPendingText(xdd).Text!)[finding.Line!.Value - 1].Should().Contain(cobId);
        WithoutLine([finding]).Should().BeEquivalentTo(WithoutLine(Check(eds, SourceValidationOptions.BaseRules).Findings.Where(f => f.Code == code)));

        ValidationReport report = DocumentChecker.CreateReport(xdd, _service, null, "1.0", DateTimeOffset.UnixEpoch);
        report.ChecksRun.Should().Equal("model validation", "CAN-IDs");
        report.Findings.Should().Contain(f => f.Code == code);
    }

    [Fact]
    public void An_XDC_is_judged_by_its_configured_CAN_IDs()
    {
        DeviceConfigurationFile configuration = CanOpenFile.Eds.ConvertToDcf(
            DeviceTemplates.All.Single(t => t.Id == "cia406").ReadDocument().DataSheet!, 5, DateTime.UnixEpoch, 500, "Encoder");
        configuration.ObjectDictionary.Objects[0x1801].SubObjects[1].ParameterValue = "0x601";
        DeviceDocument xdc = Read("node.xdc", CanOpenFile.Xdc.WriteToString(configuration), DeviceDescriptionFormat.Xdc);

        Check(xdc, SourceValidationOptions.BaseRules).Findings.Should().ContainSingle(f => f.Code == "COB002").Which.Location.Should().Be("0x1801:01");
    }

    [Fact]
    public void A_file_the_rules_cannot_read_says_that_it_was_not_checked()
    {
        ElectronicDataSheet sheet = Broken("cia402");
        DeviceDocument xdd = Xdd(sheet);
        xdd.ObjectDictionary.Objects[0x1000].ParameterName = "Device\ntype";
        string text = _service.GetPendingText(xdd).Text!;

        DocumentCheck check = Check(xdd);

        check.Analysis.IsProfileReadable.Should().BeFalse();
        check.Findings.Should().NotContain(f => f.Origin == FindingOrigin.Profile);
        ProfileObjects.Read(xdd, text).Should().BeNull();
        DocumentChecker.CreateReport(xdd, _service, ProfileOnly, "1.0", DateTimeOffset.UnixEpoch).Should().Match<ValidationReport>(r => r.ProfileStatus == "CiA 402 (not checked)" && !r.CanIdCheckRan);
    }

    [Fact]
    public void The_report_of_an_XDD_says_that_the_profile_was_checked()
    {
        ValidationReport report = DocumentChecker.CreateReport(Xdd(Broken("cia402")), _service, ProfileOnly, "1.0", DateTimeOffset.UnixEpoch);

        report.ProfileStatus.Should().Be("CiA 402 (checked)");
        report.ChecksRun.Should().Equal("model validation", "CAN-IDs", "device profile");
        report.Findings.Should().Contain(f => f.Code == "PRF001");
    }
}
