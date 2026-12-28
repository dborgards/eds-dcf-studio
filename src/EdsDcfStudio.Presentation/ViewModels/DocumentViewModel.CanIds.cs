using CommunityToolkit.Mvvm.ComponentModel;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>The CAN identifiers in a view of their own, and the identity in the overview.</content>
public sealed partial class DocumentViewModel
{
    private IdentityViewModel? _identity;

    /// <summary>The CAN identifiers; <see langword="null"/> until they were shown for the first time.</summary>
    [ObservableProperty]
    public partial CanIdsViewModel? CanIds { get; private set; }

    /// <summary>The identity in the file's header against object 0x1018, read when the overview asks for it.</summary>
    public IdentityViewModel Identity => _identity ??= new IdentityViewModel(this, _localizer);

    // Both read the whole dictionary, so only for a view that is in sight.
    private void ReloadCanIds()
    {
        if (ShowCanIds)
        {
            CanIds!.Reload();
        }
    }

    private void ReloadIdentity()
    {
        _identity = null;
        if (ShowOverview)
        {
            OnPropertyChanged(nameof(Identity));
        }
    }
}
