using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>The objects the device profile requires and allows, in the place of the source and the PDOs.</content>
public sealed partial class DocumentViewModel : IProfileHost
{
    /// <summary>The objects of the device profile; <see langword="null"/> until they were shown for the first time.</summary>
    [ObservableProperty]
    public partial ProfileViewModel? ProfileObjects { get; private set; }

    string? IProfileHost.Text => _analysis.Text;

    void IProfileHost.BeginAdd(ushort index)
    {
        BeginAddObject();
        if (StructureForm is { Kind: StructureFormKind.AddObject } form)
        {
            form.IndexText = ObjectDescriptions.Index(index);
        }
    }

    void IProfileHost.Add(IReadOnlyCollection<ProfileObject> objects, string from)
    {
        if (!CanAddObject || !CommitEditing())
        {
            return;
        }

        // Typed text that was applied just now may have given the document one of the objects.
        ProfileObject[] absent = [.. objects.Where(o => !Document.ObjectDictionary.Objects.ContainsKey(o.Index))];
        TakeOverChange change;
        try
        {
            change = Core.Validation.ProfileObjects.PrepareInsert(Document, absent, _documents.GetPendingText);
        }
        catch (DeviceDocumentException ex)
        {
            string key = $"Status_Error_{ex.Error}", reason = ex.Message;
            Reported?.Invoke(this, l => l.Format(key, Title, reason));
            return;
        }

        if (change.Taken.Count == 0)
        {
            Reported?.Invoke(this, l => l.Format("Status_NoneTakenOver", Title));
            return;
        }

        InsertObjects(change, from);
    }

    // The rules run over the whole text, so only for a view that is in sight.
    private void ReloadProfile()
    {
        if (ShowProfile)
        {
            ProfileObjects?.Reload();
        }
    }
}
