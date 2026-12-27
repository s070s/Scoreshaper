using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>
/// A card with an arrow that points out a new feature once (the look is TeachingTipStyle in App.xaml): Title in bold, the
/// Content as the short text, and Got it. The screen puts it next to its target, hides it when WizardSettings.HasSeenTip(TipName)
/// is true, and calls MarkTipSeen in the GotIt event. Got it hides the tip.
/// </summary>
public sealed class TeachingTip : ContentControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(TeachingTip), new PropertyMetadata("", OnTitleChanged));

    /// <summary>The name this tip is stored under in WizardSettings.SeenTips.</summary>
    public static readonly DependencyProperty TipNameProperty = DependencyProperty.Register(
        nameof(TipName), typeof(string), typeof(TeachingTip), new PropertyMetadata(""));

    /// <summary>Where the arrow sits: its left distance from the card's left edge (the other sides stay 0).</summary>
    public static readonly DependencyProperty ArrowMarginProperty = DependencyProperty.Register(
        nameof(ArrowMargin), typeof(Thickness), typeof(TeachingTip), new PropertyMetadata(new Thickness(20, 0, 0, 0)));

    private readonly ReturnPlace keyboard = new(() => Application.Current.MainWindow);

    public TeachingTip()
    {
        PreviewGotKeyboardFocus += (_, _) =>
        {
            if (!IsKeyboardFocusWithin)
            {
                keyboard.Remember();
            }
        };
        SetResourceReference(StyleProperty, "TeachingTipStyle");
        Loaded += (_, _) => Motion.FadeIn(this, Motion.EnterTime);
    }

    public event EventHandler? GotIt;

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string TipName
    {
        get => (string)GetValue(TipNameProperty);
        set => SetValue(TipNameProperty, value);
    }

    public Thickness ArrowMargin
    {
        get => (Thickness)GetValue(ArrowMarginProperty);
        set => SetValue(ArrowMarginProperty, value);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("PART_GotIt") is Button gotIt)
        {
            gotIt.Click += (_, _) =>
            {
                if (IsKeyboardFocusWithin)
                {
                    keyboard.GiveBack(closedForArea: false);
                }

                Visibility = Visibility.Collapsed;
                GotIt?.Invoke(this, EventArgs.Empty);
            };
        }
    }

    private static void OnTitleChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        AutomationProperties.SetName(sender, (string)eventArgs.NewValue);
    }
}
