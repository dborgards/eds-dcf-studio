using System.Globalization;
using EdsDcfNet;
using EdsDcfNet.Models;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// A document that was not read from its XML file still says what the file could not take when it
/// was first written, such as the access type <c>rww</c>, and may call a default value empty that
/// the file does not have. <c>UpdateString</c> of EdsDcfNet takes both for changes that it would
/// lose and refuses them. While this is in effect the model says there what the file says;
/// disposing it brings back what the model said.
/// </summary>
internal sealed class XmlProjection : IDisposable
{
    private readonly List<Action> _restore = [];

    private XmlProjection()
    {
    }

    public static XmlProjection Apply(DeviceDocument document, string originalText)
    {
        var projection = new XmlProjection();
        ObjectDictionary written = document.Format.IsConfiguration()
            ? CanOpenFile.Xdc.ReadString(originalText).ObjectDictionary
            : CanOpenFile.Xdd.ReadString(originalText).ObjectDictionary;

        foreach ((ushort index, CanOpenObject item) in document.ObjectDictionary.Objects)
        {
            if (!written.Objects.TryGetValue(index, out CanOpenObject? inFile))
            {
                continue;
            }

            string path = string.Create(CultureInfo.InvariantCulture, $".{nameof(document.ObjectDictionary)}.{nameof(written.Objects)}[{index}]");
            projection.Project(document, path, item.AccessType, inFile.AccessType, value => item.AccessType = value);
            projection.Project(document, path, item.DefaultValue, inFile.DefaultValue, value => item.DefaultValue = value);

            foreach ((byte subIndex, CanOpenSubObject sub) in item.SubObjects)
            {
                if (inFile.SubObjects.TryGetValue(subIndex, out CanOpenSubObject? subInFile))
                {
                    string subPath = string.Create(CultureInfo.InvariantCulture, $"{path}.{nameof(item.SubObjects)}[{subIndex}]");
                    projection.Project(document, subPath, sub.AccessType, subInFile.AccessType, value => sub.AccessType = value);
                    projection.Project(document, subPath, sub.DefaultValue, subInFile.DefaultValue, value => sub.DefaultValue = value);
                }
            }
        }

        return projection;
    }

    public void Dispose()
    {
        _restore.ForEach(restore => restore());
        _restore.Clear();
    }

    private void Project(DeviceDocument document, string path, AccessType value, AccessType inFile, Action<AccessType> set)
    {
        if (value != inFile && document.NotCarried.Contains(XmlSaveCheck.Difference($"{path}.{nameof(CanOpenObject.AccessType)}", value)))
        {
            set(inFile);
            _restore.Add(() => set(value));
        }
    }

    private void Project(DeviceDocument document, string path, string? value, string? inFile, Action<string?> set)
    {
        bool sayTheSame = string.IsNullOrEmpty(value) && string.IsNullOrEmpty(inFile);
        if (value != inFile
            && (sayTheSame || document.NotCarried.Contains(XmlSaveCheck.Difference($"{path}.{nameof(CanOpenObject.DefaultValue)}", value))))
        {
            set(inFile);
            _restore.Add(() => set(value));
        }
    }
}
