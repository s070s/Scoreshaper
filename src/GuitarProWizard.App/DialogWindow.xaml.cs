using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

public enum DialogButtonKind { Normal, Main, Danger }

/// <summary>
/// A button of the dialog. Without OnClick it closes the dialog; with OnClick (Copy details) the dialog stays open and the
/// action gets the button, so it can show "Copied".
/// </summary>
public sealed record DialogButton(
    string Text, DialogButtonKind Kind = DialogButtonKind.Normal, bool IsCancel = false, bool IsEnabled = true, Action<Button>? OnClick = null);

/// <summary>A name field in the dialog: the text it starts with, and the check that gives "" or why a name does not do (the dialog then stays open).</summary>
public sealed record DialogInput(string Text, Func<string, string> Check, string Label = "New name");

/// <summary>The one dialog: a title, a text and verb buttons ("Move 20 files", "Cancel"). Esc always closes it.</summary>
public partial class DialogWindow : Window
{
    /// <summary>The narrowest a footer button is, so short words like OK and Cancel match the wider ones (the one frame of every small window).</summary>
    private const double ButtonMinWidth = 90;

    private readonly DialogInput? input;
    private long? shownAt;

    public DialogWindow(string heading, string body, IReadOnlyList<DialogButton> buttons, DialogInput? input = null)
    {
        this.input = input;
        InitializeComponent();
        Title = ProductInfo.Name;
        if (heading.Length > 0)
        {
            // A screen reader says the question, not the product's name, when the window opens.
            System.Windows.Automation.AutomationProperties.SetName(this, heading);
        }

        HeadingText.Text = heading;
        HeadingText.Visibility = heading.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        BodyText.Text = body;
        BodyText.Visibility = body.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        BodyText.Margin = heading.Length > 0 ? new Thickness(0, 8, 0, 0) : new Thickness(0);
        AddButtons(buttons);
        PreviewKeyDown += OnPreviewKeyDown;
        ContentRendered += (sender, eventArgs) => shownAt = Environment.TickCount64;
        if (input is not null)
        {
            InputBox.Text = input.Text;
            System.Windows.Automation.AutomationProperties.SetName(InputBox, input.Label);
            InputBox.Visibility = Visibility.Visible;
            // A refusal spoke of the name as it was.
            InputBox.TextChanged += (sender, eventArgs) => ProblemText.Visibility = Visibility.Collapsed;
            Loaded += (sender, eventArgs) => FocusInput();
        }
    }

    /// <summary>For a question that a running job asks: a key meant for what was in front does not answer it.</summary>
    public bool IsAskedByJob { get; init; }

    /// <summary>The button that closed the dialog; null when Esc or the window's close button did.</summary>
    public DialogButton? Clicked { get; private set; }

    /// <summary>The text of the name field.</summary>
    public string InputText => InputBox.Text.Trim();

    private void FocusInput()
    {
        InputBox.Focus();
        InputBox.SelectAll();
    }

    private void AddButtons(IReadOnlyList<DialogButton> buttons)
    {
        // Enter does the safe thing: Cancel when there is one, otherwise the main button. With a name field Enter confirms the name.
        DialogButton? mainButton = buttons.FirstOrDefault(button => button.Kind == DialogButtonKind.Main);
        DialogButton? defaultButton = input is not null ? mainButton : buttons.FirstOrDefault(button => button.IsCancel) ?? mainButton;
        foreach (DialogButton dialogButton in buttons)
        {
            var button = new Button
            {
                Content = dialogButton.Text,
                IsEnabled = dialogButton.IsEnabled,
                IsCancel = dialogButton.IsCancel,
                IsDefault = dialogButton == defaultButton,
                Margin = new Thickness(4, 0, 4, 0),
                MinWidth = ButtonMinWidth,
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

        string problem = input is not null && !dialogButton.IsCancel ? input.Check(InputBox.Text) : "";
        if (problem.Length > 0)
        {
            ProblemText.Text = problem;
            ProblemText.Visibility = Visibility.Visible;
            FocusInput();
            return;
        }

        Clicked = dialogButton;
        Close();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs eventArgs)
    {
        bool isAnswerKey = eventArgs.Key is Key.Enter or Key.Space or Key.Escape;
        TimeSpan sinceShown = shownAt is long shown ? TimeSpan.FromMilliseconds(Environment.TickCount64 - shown) : TimeSpan.Zero;
        if (IsAskedByJob && isAnswerKey && QuestionKeys.IsIgnored(sinceShown, eventArgs.IsRepeat))
        {
            eventArgs.Handled = true;
            return;
        }

        if (eventArgs.Key == Key.Escape)
        {
            eventArgs.Handled = true;
            Close();
        }
    }
}
