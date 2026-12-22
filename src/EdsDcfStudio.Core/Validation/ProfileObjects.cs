using EdsDcfNet.Models;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Templates;

namespace EdsDcfStudio.Core.Validation;

/// <summary>An object the device profile of a document requires or allows.</summary>
/// <param name="Index">The index, with the offset of the logical device it belongs to.</param>
/// <param name="Profile">The number of the profile, for instance 402.</param>
/// <param name="IsRequired">Whether the profile requires it for what the document declares; otherwise it is optional.</param>
/// <param name="IsPresent">Whether the document has it.</param>
/// <param name="Name">Its name in the document, or in a template of the profile; <see langword="null"/> when neither has it.</param>
/// <param name="Alternatives">The indexes that satisfy the requirement in its place.</param>
/// <param name="Template">The template that has the object, to insert it from; <see langword="null"/> when the document has it or no template does.</param>
public sealed record ProfileObject(
    ushort Index, ushort Profile, bool IsRequired, bool IsPresent, string? Name, IReadOnlyList<ushort> Alternatives, DeviceTemplate? Template);

/// <summary>What the device profiles of a document ask for.</summary>
/// <param name="Objects">The objects by index; empty when the document names no profile that has a rule set.</param>
/// <param name="IsComplete">Whether the document says enough to determine every requirement.</param>
public sealed record ProfileObjectList(IReadOnlyList<ProfileObject> Objects, bool IsComplete)
{
    /// <summary>The numbers of the profiles the objects belong to, ascending.</summary>
    public IReadOnlyList<ushort> Profiles { get; } = [.. Objects.Select(o => o.Profile).Distinct().Order()];
}

/// <summary>
/// Which objects a device profile requires, which it allows and which are missing
/// (docs/decisions/0028-profile-objects-from-the-validation-rules.md).
/// </summary>
public static class ProfileObjects
{
    // The templates do not change while the application runs. Read when first asked for.
    private static readonly Lazy<IReadOnlyList<(DeviceTemplate Template, ObjectDictionary Objects)>> Templates =
        new(() => [.. DeviceTemplates.All.Select(t => (t, t.ReadDocument().ObjectDictionary))]);

    /// <summary>Determines the profile objects of a document.</summary>
    /// <param name="document">The document; it says which objects exist and what they are called.</param>
    /// <param name="text">The text of the document as it is now, which the profile rules read.</param>
    /// <returns><see langword="null"/> for an XDD or XDC, whose text the rules cannot read, and for a document without text.</returns>
    public static ProfileObjectList? Read(DeviceDocument document, string? text)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (text is null || !document.Format.IsIni())
        {
            return null;
        }

        CanOpenProfileDescription description = CanOpenDeviceProfiles.DescribeString(
            text, document.Format == DeviceDescriptionFormat.Dcf ? CanOpenIniFormat.Dcf : CanOpenIniFormat.Eds);
        return new ProfileObjectList([.. description.Objects.Select(o => Describe(document, o))], description.IsComplete);
    }

    /// <summary>
    /// The change that adds the given objects as the templates have them, as one step. Objects
    /// without a template and those the document has already are left out.
    /// </summary>
    /// <param name="target">The document to change; it is as it was when this returns.</param>
    /// <param name="objects">The objects to add.</param>
    /// <param name="render">The text a save of <paramref name="target"/> would write now (<see cref="IDeviceDocumentService.GetPendingText"/>).</param>
    /// <exception cref="DeviceDocumentException">The objects cannot be brought into the target's format.</exception>
    public static TakeOverChange PrepareInsert(DeviceDocument target, IReadOnlyCollection<ProfileObject> objects, Func<DeviceDocument, PendingText> render)
    {
        ArgumentNullException.ThrowIfNull(objects);

        // The objects can come from several templates; collected in one document they are one change.
        DeviceDocument source = DeviceDocument.ForNewDataSheet("profile.eds", new ElectronicDataSheet());
        foreach (ProfileObject item in objects.Where(o => o.Template is not null))
        {
            CanOpenObject original = Templates.Value.First(t => t.Template == item.Template).Objects.Objects[item.Index];
            ObjectStructure.AddObject(source, ObjectCopy.To(original, item.Index)).Apply();
        }

        return ObjectGroup.PrepareInsert(target, source, [.. objects.Select(o => o.Index)], render);
    }

    private static ProfileObject Describe(DeviceDocument document, CanOpenProfileObject item)
    {
        bool required = item.Requirement == CanOpenProfileRequirement.Required;
        if (document.ObjectDictionary.Objects.TryGetValue(item.Index, out CanOpenObject? present))
        {
            return new ProfileObject(item.Index, item.Profile, required, true, present.ParameterName, item.Alternatives, null);
        }

        // Objects of the communication profile are the same for every device; the others are the profile's own.
        (DeviceTemplate? template, ObjectDictionary? objects) = Templates.Value.FirstOrDefault(
            t => (item.Index < 0x2000 || t.Template.DeviceProfile == item.Profile) && t.Objects.Objects.ContainsKey(item.Index));
        return new ProfileObject(item.Index, item.Profile, required, false, objects?.Objects[item.Index].ParameterName, item.Alternatives, template);
    }
}
