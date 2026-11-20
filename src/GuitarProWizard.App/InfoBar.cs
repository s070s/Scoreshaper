using System.Windows;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>The four looks of a notice: the colour and the icon follow the kind.</summary>
public enum NoticeKind { Info, Success, Warning, Error }

/// <summary>
/// The one notice of the window (the look is the InfoBar style in App.xaml): an icon, the content (a bold sentence
/// and a short one) and an optional button in the Action slot. In Windows' high contrast mode the colours are the
/// system colours with a thick outline.
/// </summary>
public sealed class InfoBar : ContentControl
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(NoticeKind), typeof(InfoBar), new PropertyMetadata(NoticeKind.Info));

    /// <summary>The button of the notice; null leaves no room for one.</summary>
    public static readonly DependencyProperty ActionProperty = DependencyProperty.Register(
        nameof(Action), typeof(object), typeof(InfoBar), new PropertyMetadata(null));

    private static readonly DependencyPropertyKey IsHighContrastPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsHighContrast), typeof(bool), typeof(InfoBar), new PropertyMetadata(SystemParameters.HighContrast));

    public static readonly DependencyProperty IsHighContrastProperty = IsHighContrastPropertyKey.DependencyProperty;

    static InfoBar()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(InfoBar), new FrameworkPropertyMetadata(typeof(InfoBar)));
    }

    public InfoBar()
    {
        Loaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
            SetValue(IsHighContrastPropertyKey, SystemParameters.HighContrast);
        };
        Unloaded += (_, _) => SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
    }

    public NoticeKind Kind
    {
        get => (NoticeKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public object? Action
    {
        get => GetValue(ActionProperty);
        set => SetValue(ActionProperty, value);
    }

    public bool IsHighContrast => (bool)GetValue(IsHighContrastProperty);

    private void OnSystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(SystemParameters.HighContrast))
        {
            SetValue(IsHighContrastPropertyKey, SystemParameters.HighContrast);
        }
    }
}
