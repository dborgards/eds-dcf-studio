using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>Copying objects to the clipboard and pasting them (docs/decisions/0047-copied-objects-and-replaced-texts.md).</content>
public sealed partial class DocumentViewModel
{
    /// <summary>
    /// Copies the selected objects with their sub-objects; a selected sub-object stands for its
    /// object. Other applications get the addresses of the selected entries as text.
    /// </summary>
    public Task CopyObjectsAsync() => SelectedEntry is { } entry ? CopyObjectsAsync(entry) : Task.CompletedTask;

    private async Task CopyObjectsAsync(ObjectEntryViewModel entry)
    {
        // Typed text is applied first, so that the copy has it; an invalid one stops the action, with its message.
        if (!CommitEditing())
        {
            return;
        }

        IReadOnlyList<ushort> indexes = IsOneOfSeveral(entry) ? SelectedIndexes : [entry.Index];
        string addresses = SelectedAddressesFor(entry) ?? entry.FullAddress;
        string objects;
        try
        {
            objects = ObjectClipboard.Write(Document, indexes);
        }
        catch (DeviceDocumentException ex)
        {
            string key = $"Status_Error_{ex.Error}", title = Title, reason = ex.Message;
            Say(l => l.Format(key, title, reason));
            return;
        }

        await _clipboard.SetObjectsAsync(addresses, objects);
        int count = indexes.Count;
        Say(l => l.Format("Status_ObjectsCopied", count));
    }

    /// <summary>
    /// Adds the objects on the clipboard at the indexes they were copied from. Where one of these
    /// cannot be used, a form asks for another place; nothing is replaced.
    /// </summary>
    public async Task PasteObjectsAsync()
    {
        DeviceDocument? objects = ObjectClipboard.Read(await _clipboard.GetObjectsAsync());
        if (objects is null)
        {
            Say(l => l["Status_NothingToPaste"]);
            return;
        }

        if (!CanAddObject || !CommitEditing())
        {
            return;
        }

        CloseStructureForm();
        ushort first = ObjectClipboard.FirstIndex(objects);
        (IndexProblem problem, int index) = ObjectClipboard.Check(Document, objects, first);
        if (problem == IndexProblem.None)
        {
            Paste(objects);
        }
        else
        {
            OpenPaste(objects, first, (ushort)index);
        }
    }

    private void OpenPaste(DeviceDocument objects, ushort first, ushort taken)
    {
        int count = objects.ObjectDictionary.Objects.Count;
        string firstText = ObjectDescriptions.Index(first), takenText = ObjectDescriptions.Index(taken);
        StructureForm = new StructureFormViewModel(
            StructureFormKind.Paste,
            _localizer,
            l => l.Format("Form_Paste", count),
            form =>
            {
                if (form.TryGetPasteIndex(Document, objects, out ushort to))
                {
                    Paste(ObjectClipboard.MovedTo(objects, to));
                }
            },
            form => form.TryGetPasteIndex(Document, objects, out _),
            CloseStructureForm,
            hint: l => count == 1 ? l.Format("Form_PasteHint", firstText) : l.Format("Form_PasteHintSeveral", takenText, firstText),
            suggestion: ObjectClipboard.NextFree(Document, objects) is { } free ? ObjectDescriptions.Index(free) : string.Empty,
            sourceType: objects.ObjectDictionary.Objects[first].ObjectType);
    }

    private void Paste(DeviceDocument objects)
    {
        CloseStructureForm();
        TakeOverChange change;
        try
        {
            change = ObjectGroup.PrepareInsert(Document, objects, objects.ObjectDictionary.Objects.Keys, _documents.GetPendingText);
        }
        catch (DeviceDocumentException ex)
        {
            string key = $"Status_Error_{ex.Error}", name = objects.FileName, reason = ex.Message;
            Say(l => l.Format(key, name, reason));
            return;
        }

        if (change.Taken.Count == 0)
        {
            Say(l => l.Format("Status_NoneTakenOver", Title));
            return;
        }

        InsertObjects(change, objects.FileName);
    }

    private void Say(Func<ILocalizer, string> message) => Reported?.Invoke(this, message);
}
