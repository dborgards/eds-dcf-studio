using EdsDcfNet;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// <c>UpdateString</c> of EDS and DCF, with a way around two changes of the object type that the
/// library cannot write in one go (docs/decisions/0017-object-lists-and-structure-changes.md).
/// </summary>
/// <remarks>
/// The library compares what its writer makes of the file with what it makes of the model, and
/// changes the lines that differ. A <c>CompactSubObj</c> at a VAR is in neither, so the line stays,
/// and an <c>AccessType</c> the file leaves out has another default for a DOMAIN than for a VAR.
/// Only when the update fails is the text first brought, by the library as well, into a form that
/// states these keys, and then updated.
/// </remarks>
internal static class IniTextUpdate
{
    public static string Eds(string originalText, ElectronicDataSheet model) => Update(
        originalText,
        text => CanOpenFile.Eds.UpdateString(text, model),
        () =>
        {
            ElectronicDataSheet written = CanOpenFile.Eds.ReadString(originalText);
            return StateKeys(written.ObjectDictionary, model.ObjectDictionary) ? CanOpenFile.Eds.UpdateString(originalText, written) : null;
        });

    public static string Dcf(string originalText, DeviceConfigurationFile model) => Update(
        originalText,
        text => CanOpenFile.Dcf.UpdateString(text, model),
        () =>
        {
            DeviceConfigurationFile written = CanOpenFile.Dcf.ReadString(originalText);
            return StateKeys(written.ObjectDictionary, model.ObjectDictionary) ? CanOpenFile.Dcf.UpdateString(originalText, written) : null;
        });

    private static string Update(string originalText, Func<string, string> update, Func<string?> prepare)
    {
        try
        {
            return update(originalText);
        }
        catch (WriteException)
        {
            if (prepare() is not { } prepared)
            {
                throw;
            }

            return update(prepared);
        }
    }

    // Changes what the file says where its object is another one now; false when there is nothing to do.
    private static bool StateKeys(ObjectDictionary written, ObjectDictionary current)
    {
        bool changed = false;
        foreach (CanOpenObject before in written.Objects.Values)
        {
            CanOpenObject? now = current.Objects.GetValueOrDefault(before.Index);
            if (IsCompactVar(before) && !IsCompactVar(now))
            {
                before.ObjectType = CanOpenObjectType.Array;
                changed = true;
            }
            else if (now is not null && now.ObjectType != before.ObjectType
                && (now.ObjectType == CanOpenObjectType.Domain || before.ObjectType == CanOpenObjectType.Domain))
            {
                // Any other access type will do: the line is there then, and the update corrects it.
                before.AccessType = now.AccessType == AccessType.Constant ? AccessType.WriteOnly : AccessType.Constant;
                changed = true;
            }
        }

        return changed;
    }

    private static bool IsCompactVar(CanOpenObject? item)
        => item is { ObjectType: CanOpenObjectType.Var } && ObjectStructure.IsCompact(item);
}
