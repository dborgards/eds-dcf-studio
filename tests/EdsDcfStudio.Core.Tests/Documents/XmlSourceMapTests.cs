using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Documents;

public sealed class XmlSourceMapTests
{
    // One element, attribute or text of interest per line, so that a test names a line by what is on it.
    private const string Sample = """
        <?xml version="1.0" encoding="utf-8"?>
        <co:ISO15745ProfileContainer xmlns:co="http://www.canopen.org/xml/1.1" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <ISO15745Profile>
            <ProfileBody xsi:type="co:ProfileBody_Device_CANopen"
                         fileName="valve.xdc"
                         fileCreator="Tool">
              <co:DeviceIdentity>
                <co:vendorName></co:vendorName>
                <co:vendorID>0x1</co:vendorID>
                <co:orderNumber>A-1</co:orderNumber>
                <co:version versionType="SW">1.4</co:version>
                <co:version versionType="FW">7</co:version>
              </co:DeviceIdentity>
              <ApplicationProcess>
                <dataTypeList>
                  <array name="A" uniqueID="UID_A" />
                  <struct name="S" uniqueID="UID_S">
                    <varDeclaration name="a" uniqueID="UID_S_a" />
                    <varDeclaration name="b"
                                    uniqueID="UID_S_b" />
                  </struct>
                </dataTypeList>
                <functionTypeList>
                  <functionType name="F" uniqueID="UID_F">
                    <interfaceList>
                      <inputVars>
                        <varDeclaration name="in" uniqueID="UID_IN" />
                      </inputVars>
                    </interfaceList>
                  </functionType>
                </functionTypeList>
                <functionInstanceList>
                  <functionInstance name="I" uniqueID="UID_I" typeIDRef="UID_F" />
                </functionInstanceList>
                <parameterList>
                  <parameter uniqueID="UID_P1" />
                  <parameter uniqueID="UID_P2">
                    <allowedValues
                      templateIDRef="UID_T" />
                  </parameter>
                </parameterList>
                <parameterGroupList>
                  <parameterGroup uniqueID="UID_G">
                    <parameterGroup uniqueID="UID_G_G" />
                  </parameterGroup>
                </parameterGroupList>
              </ApplicationProcess>
            </ProfileBody>
          </ISO15745Profile>
          <ISO15745Profile>
            <ProfileBody xsi:type="co:ProfileBody_CommunicationNetwork_CANopen">
              <ApplicationLayers>
                <co:CANopenObjectList>
                  <CANopenObject index="1000" name="Device Type" objectType="7" />
                  <!-- between -->
                  <CANopenObject index="0x1018"
                                 name="Identity"
                                 objectType="9">
                    <CANopenSubObject subIndex="00" name="Entries" />
                    <CANopenSubObject subIndex="01"
                                      name="Vendor"
                                      actualValue="5"
                                      />
                  </CANopenObject>
                  <CANopenObject index="6000" name="Status" />
                </co:CANopenObjectList>
              </ApplicationLayers>
              <NetworkManagement>
                <CANopenGeneralFeatures
                  granularity="8"
                  bootUpSlave="true"
                  layerSettingServiceSlave="true"
                  dynamicChannels="0" />
                <CANopenMasterFeatures
                  flyingMaster="true"
                  bootUpMaster="true" />
                <deviceCommissioning nodeName="N"
                  nodeID="5"
                  actualBaudRate="250 Kbps"
                  networkNumber="1" />
              </NetworkManagement>
            </ProfileBody>
          </ISO15745Profile>
        </co:ISO15745ProfileContainer>
        """;

    private static readonly string[] Lines = SourceMap.SplitLines(Sample);

    private static SourceMap Map(string text) => SourceMap.ParseXml(text, SourceMap.SplitLines(text).Length);

    private static int LineWith(string text, int from = 1) => Array.FindIndex(Lines, from - 1, l => l.Contains(text, StringComparison.Ordinal)) + 1;

    [Fact]
    public void An_object_has_the_lines_of_its_element_with_its_sub_objects()
    {
        SourceMap map = Map(Sample);

        map.LineCount.Should().Be(Lines.Length);
        map.Sections.Should().BeEmpty();
        map.TryGetLines(0x1000, null, out int first, out int last).Should().BeTrue();
        (first, last).Should().Be((LineWith("index=\"1000\""), LineWith("index=\"1000\"")));

        map.TryGetLines(0x1018, null, out first, out last).Should().BeTrue();
        (first, last).Should().Be((LineWith("index=\"0x1018\""), LineWith("</CANopenObject>")));

        map.TryGetLines(0x1018, 1, out first, out last).Should().BeTrue();
        (first, last).Should().Be((LineWith("subIndex=\"01\""), LineWith("</CANopenObject>") - 1));
    }

    [Fact]
    public void A_missing_sub_object_is_found_at_its_object_and_a_missing_object_nowhere()
    {
        SourceMap map = Map(Sample);

        map.TryGetLines(0x1018, 9, out int first, out _).Should().BeTrue();
        first.Should().Be(LineWith("index=\"0x1018\""));
        map.TryGetLines(0x2000, null, out first, out int last).Should().BeFalse();
        (first, last).Should().Be((0, 0));
    }

    [Fact]
    public void A_line_belongs_to_the_innermost_object_written_on_it()
    {
        SourceMap map = Map(Sample);

        At("index=\"1000\"").Should().Be(new SourceObject(0x1000, null));
        At("name=\"Identity\"").Should().Be(new SourceObject(0x1018, null));
        At("subIndex=\"00\"").Should().Be(new SourceObject(0x1018, 0));
        At("name=\"Vendor\"").Should().Be(new SourceObject(0x1018, 1));
        At("</CANopenObject>").Should().Be(new SourceObject(0x1018, null));
        At("<!-- between -->").Should().BeNull();
        At("vendorName").Should().BeNull();

        SourceObject? At(string text) => map.TryGetObject(LineWith(text), out SourceObject address) ? address : null;
    }

    [Fact]
    public void A_line_with_several_sub_objects_is_the_objects_and_one_with_several_objects_nobodys()
    {
        SourceMap map = Map(Document("""
            <CANopenObject index="1018"><CANopenSubObject subIndex="00" />
            <CANopenSubObject subIndex="01" /><CANopenSubObject subIndex="02" /><CANopenSubObject subIndex="03" />
            <CANopenSubObject subIndex="04" />
            <CANopenSubObject subIndex="05" /></CANopenObject><CANopenObject index="1019"><CANopenSubObject subIndex="00" />
            </CANopenObject>
            """));

        At(2).Should().Be(new SourceObject(0x1018, null));
        At(3).Should().Be(new SourceObject(0x1018, null));
        At(4).Should().Be(new SourceObject(0x1018, 4));
        At(5).Should().BeNull();
        At(6).Should().Be(new SourceObject(0x1019, null));

        SourceObject? At(int line) => map.TryGetObject(line, out SourceObject address) ? address : null;
    }

    [Fact]
    public void Elements_without_a_usable_address_are_passed_over_and_the_last_of_two_counts()
    {
        SourceMap map = Map(Document("""
            <CANopenObject name="none" />
            <CANopenObject index="zz" />
            <CANopenObject index="2000"><CANopenSubObject subIndex="zz" /><CANopenSubObject subIndex="100" /></CANopenObject>
            <CANopenObject index="2000">
            <CANopenSubObject name="no sub-index means 0" />
            </CANopenObject>
            """));

        map.TryGetObject(2, out _).Should().BeFalse();
        map.TryGetObject(3, out _).Should().BeFalse();
        map.LineOf("ObjectDictionary.Objects[0x2000]").Should().Be(5);
        map.LineOf("ObjectDictionary.Objects[0x2000].SubObjects[0x00]").Should().Be(6);
    }

    [Theory]
    [InlineData("ObjectDictionary.Objects[0x1000]", "index=\"1000\"")]
    [InlineData("ObjectDictionary.Objects[0x1018].ParameterName", "name=\"Identity\"")]
    [InlineData("ObjectDictionary.Objects[0x1018].ObjectType", "objectType=\"9\"")]
    [InlineData("ObjectDictionary.Objects[0x1018].SubNumber", "index=\"0x1018\"")]
    [InlineData("ObjectDictionary.Objects[0x1018].SubObjects[0x01].ParameterValue", "actualValue=\"5\"")]
    [InlineData("ObjectDictionary.Objects[0x1018].SubObjects[0x01].DataType", "subIndex=\"01\"")]
    [InlineData("ObjectDictionary.Objects[0x1018].SubObjects[0x09].ParameterName", "index=\"0x1018\"")]
    [InlineData("ObjectDictionary.Objects[0x1001]", "<co:CANopenObjectList>")]
    [InlineData("ObjectDictionary.MandatoryObjects", "<co:CANopenObjectList>")]
    [InlineData("ObjectDictionary", "<co:CANopenObjectList>")]
    [InlineData("FileInfo.FileName", "fileName=")]
    [InlineData("FileInfo.CreatedBy", "fileCreator=")]
    [InlineData("FileInfo.Creator", "fileCreator=")]
    [InlineData("FileInfo.ModificationDate", "ProfileBody_Device_CANopen")]
    [InlineData("DeviceInfo.VendorName", "<co:vendorName>")]
    [InlineData("DeviceInfo.VendorNumber", "<co:vendorID>")]
    [InlineData("DeviceInfo.OrderCode", "<co:orderNumber>")]
    [InlineData("DeviceInfo.RevisionNumber", "versionType=\"FW\"")]
    [InlineData("DeviceInfo.ProductName", "<co:DeviceIdentity>")]
    [InlineData("DeviceInfo.Granularity", "granularity=")]
    [InlineData("DeviceInfo.SimpleBootUpSlave", "bootUpSlave=")]
    [InlineData("DeviceInfo.LSS_Supported", "layerSettingServiceSlave=")]
    [InlineData("DeviceInfo.DynamicChannelsSupported", "dynamicChannels=")]
    [InlineData("DeviceInfo.FlyingMaster", "flyingMaster=")]
    [InlineData("DeviceInfo.SimpleBootUpMaster", "bootUpMaster=")]
    [InlineData("DeviceInfo.CompactPDO", null)]
    [InlineData("DeviceCommissioning.NodeId", "nodeID=")]
    [InlineData("DeviceCommissioning.Baudrate", "actualBaudRate=")]
    [InlineData("DeviceCommissioning.NetNumber", "networkNumber=")]
    [InlineData("DeviceCommissioning.NetworkName", "<deviceCommissioning")]
    [InlineData("ApplicationProcess", "<ApplicationProcess>")]
    [InlineData("ApplicationProcess.DataTypeList.Arrays[0].ElementType", "<array")]
    [InlineData("ApplicationProcess.DataTypeList.Structs[0].VarDeclarations[1].UniqueId", "uniqueID=\"UID_S_b\"")]
    [InlineData("ApplicationProcess.DataTypeList.Structs[4].UniqueId", "<dataTypeList>")]
    [InlineData("ApplicationProcess.FunctionTypeList[0].InterfaceList.InputVars[0].UniqueId", "UID_IN")]
    [InlineData("ApplicationProcess.FunctionInstanceList.FunctionInstances[0].TypeIdRef", "<functionInstance name=")]
    [InlineData("ApplicationProcess.ParameterList[1].AllowedValues.TemplateIdRef", "templateIDRef=")]
    [InlineData("ApplicationProcess.ParameterList[1].AllowedValues", "<allowedValues")]
    [InlineData("ApplicationProcess.ParameterGroupList[0].SubGroups[0].ParameterRefs", "UID_G_G")]
    [InlineData("ApplicationProcess.Unknown[0]", "<ApplicationProcess>")]
    [InlineData("SupportedModules[0].Comments.Lines", null)]
    [InlineData("Comments.Lines", null)]
    [InlineData("SomeModule.Name", null)]
    [InlineData("DynamicChannels1", null)]
    [InlineData("AdditionalSections", null)]
    [InlineData("DynamicChannel[0]", null)]
    public void A_path_of_the_model_leads_to_the_line_that_holds_the_value(string path, string? onLine)
        => Map(Sample).LineOf(path).Should().Be(onLine is null ? null : LineWith(onLine));

    [Theory]
    [InlineData("FileInfo.FileName", 2)]
    [InlineData("DeviceInfo.VendorName", null)]
    [InlineData("DeviceInfo.Granularity", null)]
    [InlineData("DeviceCommissioning.NodeId", 2)]
    [InlineData("ApplicationProcess.ParameterList[0]", null)]
    [InlineData("ObjectDictionary.Objects[0x1000]", null)]
    public void What_the_file_leaves_out_leads_to_where_it_belongs_or_nowhere(string path, int? line)
        => Map("<c xmlns:x=\"urn:x\"><ISO15745Profile><ProfileBody /><ProfileBody x:type=\"other\" />\n<ProfileBody x:type=\"ProfileBody_CommunicationNetwork_CANopen\" /></ISO15745Profile></c>")
            .LineOf(path).Should().Be(line);

    [Fact]
    public void Parts_that_stand_alone_lead_to_what_is_around_them()
    {
        SourceMap device = Map("<c xmlns:x=\"urn:x\"><ISO15745Profile>\n<ProfileBody x:type=\"ProfileBody_Device_CANopen\" /></ISO15745Profile></c>");
        device.LineOf("DeviceInfo.VendorName").Should().Be(2);
        device.LineOf("DeviceInfo.Granularity").Should().BeNull();
        device.LineOf("DeviceCommissioning.NodeId").Should().BeNull();

        SourceMap network = Map("<c xmlns:x=\"urn:x\"><ISO15745Profile><ProfileBody x:type=\"ProfileBody_CommunicationNetwork_CANopen\">\n<NetworkManagement /></ProfileBody></ISO15745Profile></c>");
        network.LineOf("DeviceCommissioning.NodeId").Should().Be(2);
        network.LineOf("DeviceInfo.Granularity").Should().BeNull();

        Map("<c />").LineOf("FileInfo.FileName").Should().BeNull();
        Map("<c />").LineOf("ObjectDictionary").Should().BeNull();
    }

    [Fact]
    public void A_version_that_does_not_say_what_of_is_no_revision_number()
    {
        SourceMap map = Map("<c xmlns:x=\"urn:x\"><ISO15745Profile><ProfileBody x:type=\"ProfileBody_Device_CANopen\">\n<DeviceIdentity>\n<version>7</version></DeviceIdentity></ProfileBody></ISO15745Profile></c>");

        map.LineOf("DeviceInfo.RevisionNumber").Should().Be(2);
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void Line_endings_do_not_change_the_lines(string ending)
        => Map(Sample.ReplaceLineEndings(ending)).LineOf("DeviceCommissioning.NodeId").Should().Be(LineWith("nodeID="));

    [Fact]
    public void Text_that_is_no_well_formed_xml_has_no_lines()
        => Map("<a><b></a>").Should().BeSameAs(SourceMap.Empty);

    [Fact]
    public void In_an_eds_a_path_leads_to_the_section_of_its_object()
    {
        var map = SourceMap.Parse("[FileInfo]\nFileName=a\n[1018]\nParameterName=x\n");

        map.LineOf("ObjectDictionary.Objects[0x1018].DefaultValue").Should().Be(3);
        map.LineOf("ObjectDictionary.Objects[0x2000]").Should().BeNull();
        map.LineOf("FileInfo.FileName").Should().BeNull();
    }

    [Fact]
    public async Task Every_finding_of_a_broken_xdd_names_the_line_of_the_value()
    {
        string text = (await File.ReadAllTextAsync(TestFiles.PathOf("roundtrip/lf.xdd"), TestContext.Current.CancellationToken))
            .Replace("<co:vendorName>Example Vendor<", "<co:vendorName><", StringComparison.Ordinal)
            .Replace("name=\"Vendor ID\"", "name=\"\"", StringComparison.Ordinal);
        string[] lines = SourceMap.SplitLines(text);
        string path = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.xdd");
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        try
        {
            var service = new DeviceDocumentService();
            DocumentCheck check = DocumentChecker.Check(await service.OpenAsync(path, TestContext.Current.CancellationToken), service);

            Line("DeviceInfo.VendorName").Should().Contain("<co:vendorName>");
            Line("ObjectDictionary.Objects[0x1018].SubObjects[0x01].ParameterName").Should().Contain("subIndex=\"01\" name=\"\"");
            check.ToReportFindings().Should().OnlyContain(f => f.Line != null);

            string Line(string at) => lines[check.Findings.Single(f => f.Path == at).Line!.Value - 1];
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_finding_of_a_further_check_without_a_line_gets_that_of_its_path()
    {
        DocumentFinding known = DocumentFinding.FromModel(new ValidationIssue("DeviceInfo.VendorName", "a")) with { Line = 1 };
        DocumentFinding unknown = known with { Path = "DeviceInfo.VendorNumber", Line = null };

        DocumentFindings.Merge([], [], Map(Sample), further: [known, unknown]).Select(f => f.Line).Should().Equal(1, LineWith("<co:vendorID>"));
        DocumentFinding keyed = unknown with { Path = "ObjectDictionary.Objects[0x1018]", ObjectIndex = 0x1018, Key = "ObjectType" };
        DocumentFindings.Merge([], [], Map(Sample), further: [keyed]).Single().Line.Should().Be(LineWith("objectType=\"9\""), "the key says which value of the object is meant");
        DocumentFindings.Merge([], [], Map(Sample), further: [keyed with { Key = null }]).Single().Line.Should().Be(LineWith("index=\"0x1018\""));
        DocumentFindings.Merge([], [], Map(Sample), further: [keyed with { Key = "" }]).Single().Line.Should().Be(LineWith("index=\"0x1018\""));
        DocumentFindings.Merge([], [], null, further: [unknown]).Single().Line.Should().BeNull();
    }

    private static string Document(string objects)
        => "<c xmlns:x=\"urn:x\"><ISO15745Profile><ProfileBody x:type=\"ProfileBody_CommunicationNetwork_CANopen\"><ApplicationLayers><CANopenObjectList>\n"
            + objects + "</CANopenObjectList></ApplicationLayers></ProfileBody></ISO15745Profile></c>";
}
