using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Core.Tests.Mapping;

/// <summary>The sample device with three SRDOs: the second one has the values and the signature of a published example.</summary>
internal static class SafetyDevice
{
    public static DeviceDocument Eds() => DeviceDocument.ForNewDataSheet("safety-encoder.eds", CanOpenFile.Eds.ReadFile(TestFiles.PathOf("safety-encoder.eds")));

    public static DeviceDocument Dcf() => DeviceDocument.ForNewConfiguration("safety-encoder.dcf", CanOpenFile.Dcf.ReadFile(TestFiles.PathOf("safety-encoder.dcf")));

    public static Srdo Srdo(this DeviceDocument document, int number) => SrdoReader.Read(document).Single(s => s.Number == number);

    public static CanOpenObject Object(this DeviceDocument document, ushort index) => document.ObjectDictionary.Objects[index];

    public static CanOpenSubObject Sub(this DeviceDocument document, ushort index, byte subIndex) => document.Object(index).SubObjects[subIndex];

    public static string?[] Defaults(this DeviceDocument document, ushort index)
        => [.. document.Object(index).SubObjects.OrderBy(s => s.Key).Select(s => s.Value.DefaultValue)];
}
