using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

public enum DialogButtonKind { Normal, Main, Danger }

/// <summary>
/// A button of the dialog. Without OnClick it closes the dialog; with OnClick (Copy details) the dialog stays open and the
/// action gets the button, so it can show "Copied".
/// </summary>
public sealed record DialogButton(
    string Text, DialogButtonKind Kind = DialogButtonKind.Normal, bool IsCancel = false, bool IsEnabled = true, Action<Button>? OnClick = null);

/// <summary>The one dialog: a title, a text and verb buttons ("Move 20 files", "Cancel"). Esc always closes it.</summary>
public partial class DialogWindow : Window
{
    public DialogWindow(string heading, string body, IReadOnlyList<DialogButton> buttons)
    {
        InitializeComponent();
        Title = ProductInfo.Name;
        HeadingText.Text = heading;
        HeadingText.Visibility = heading.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        BodyText.Text = body;
        BodyText.Visibility = body.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        BodyText.Margin = heading.Length > 0 ? new Thickness(0, 8, 0, 0) : new Thickness(0);
        AddButtons(buttons);
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>The button that closed the dialog; null when Esc or the window's close button did.</summary>
    public DialogButton? Clicked { get; private set; }

    private void AddButtons(IReadOnlyList<DialogButton> buttons)
    {
        // Enter does the safe thing: Cancel when there is one, otherwise the main button.
        DialogButton? defaultButton = buttons.FirstOrDefault(button => button.IsCancel) ?? buttons.FirstOrDefault(button => button.Kind == DialogButtonKind.Main);
        foreach (DialogButton dialogButton in buttons)
        {
            var button = new Button
            {
                Content = dialogButton.Text,
                IsEnabled = dialogButton.IsEnabled,
                IsCancel = dialogButton.IsCancel,
                IsDefault = dialogButton == defaultButton,
                Margin = new Thickness(4, 0, 4, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            if (dialogButton.Kind == DialogButtonKind.Main)
            {
                button.Style = (Style)FindResource("AccentButtonStyle");
            }
            else if (dialogButton.Kind == DialogButtonKind.Danger)
            {
                button.Style = (Style)FindResource("DangerButton");
            }

            button.Click += (sender, eventArgs) => OnButtonClick(dialogButton, button);
            ButtonRow.Children.Add(button);
        }
    }

    private void OnButtonClick(DialogButton dialogButton, Button button)
    {
        if (dialogButton.OnClick != null)
        {
            dialogButton.OnClick(button);
            return;
        }

        Clicked = dialogButton;
        Close();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Escape)
        {
            eventArgs.Handled = true;
            Close();
        }
    }
}
