using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// A question with two answers, or three (<see cref="OfferSave"/>); closes with <see langword="true"/> for the confirming one. The
/// caller supplies the texts, already translated.
/// </summary>
public sealed partial class ConfirmDialog : Window
{
    private readonly double _width;
    private Func<string, bool> _accepts = _ => true;

    public ConfirmDialog()
    {
        InitializeComponent();
        _width = Width;
    }

    /// <summary>The size of the dialog's content and width in percent, as the main window's interface has it.</summary>
    public int ZoomPercent
    {
        set
        {
            double scale = value / 100.0;
            ZoomRoot.LayoutTransform = new ScaleTransform(scale, scale);
            Width = _width * scale;
        }
    }

    public string? Message
    {
        get => MessageText.Text;
        set => MessageText.Text = value;
    }

    public string? ConfirmText
    {
        get => ConfirmButton.Content as string;
        set => ConfirmButton.Content = value;
    }

    public string? CancelText
    {
        get => CancelButton.Content as string;
        set => CancelButton.Content = value;
    }

    /// <summary>Whether the dialog was closed with the button of <see cref="OfferSave"/>.</summary>
    public bool IsSaveChosen { get; private set; }

    /// <summary>
    /// Adds a third answer, which saves first. It becomes the default, the answer of Enter; Escape and the
    /// close box still cancel.
    /// </summary>
    /// <param name="text">The text of its button.</param>
    public void OfferSave(string text)
    {
        SaveButton.Content = text;
        (SaveButton.IsVisible, SaveButton.IsDefault, CancelButton.IsDefault) = (true, true, false);
    }

    /// <summary>Shows lines below the question that say what it is about.</summary>
    /// <param name="name">What the lines are, for a screen reader.</param>
    /// <param name="lines">The lines.</param>
    public void SetDetails(string name, IEnumerable<string> lines)
    {
        DetailsText.Text = string.Join('\n', lines);
        DetailsText.IsVisible = true;
        AutomationProperties.SetName(DetailsText, name);
    }

    /// <summary>What was typed after <see cref="AskFor"/>.</summary>
    public string Input => InputBox.Text ?? string.Empty;

    /// <summary>Asks for a value. It can be confirmed, also with Enter, only once it is a valid one.</summary>
    /// <param name="name">What the value is.</param>
    /// <param name="hint">What it can be.</param>
    /// <param name="accepts">Whether a text is valid.</param>
    public void AskFor(string name, string hint, Func<string, bool> accepts)
    {
        _accepts = accepts;
        (InputLabel.Text, InputHint.Text, InputPanel.IsVisible) = (name, hint, true);
        AutomationProperties.SetName(InputBox, name);
        AutomationProperties.SetHelpText(InputBox, hint);
        (CancelButton.IsDefault, ConfirmButton.IsDefault, ConfirmButton.IsEnabled) = (false, true, false);
        Opened += (_, _) => InputBox.Focus();
    }

    private void OnInput(object? sender, TextChangedEventArgs e) => ConfirmButton.IsEnabled = _accepts(Input);

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        IsSaveChosen = true;
        Close(true);
    }

    private void OnConfirm(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
