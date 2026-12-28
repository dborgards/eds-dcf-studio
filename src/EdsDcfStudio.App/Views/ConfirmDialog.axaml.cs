using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// A question with two answers; closes with <see langword="true"/> for the confirming one. The
/// caller supplies the texts, already translated.
/// </summary>
public sealed partial class ConfirmDialog : Window
{
    private readonly double _width;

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

    /// <summary>Shows lines below the question that say what it is about.</summary>
    /// <param name="name">What the lines are, for a screen reader.</param>
    /// <param name="lines">The lines.</param>
    public void SetDetails(string name, IEnumerable<string> lines)
    {
        DetailsText.Text = string.Join('\n', lines);
        DetailsText.IsVisible = true;
        AutomationProperties.SetName(DetailsText, name);
    }

    private void OnConfirm(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
