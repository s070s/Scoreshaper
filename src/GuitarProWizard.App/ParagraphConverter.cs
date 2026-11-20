using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace GuitarProWizard.App;

/// <summary>
/// Splits a text at its first blank line into a headline and the rest. The parameter says what to give back: "Headline" (the
/// first paragraph, or nothing when the text has one paragraph only), "Body" (the rest, or the whole text when it has one
/// paragraph) or "HasHeadline" (Visible when there is a headline, so an icon can go with it).
/// </summary>
public sealed class ParagraphConverter : IValueConverter
{
    private const string ParagraphBreak = "\n\n";

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string text = value as string ?? "";
        int breakAt = text.IndexOf(ParagraphBreak, StringComparison.Ordinal);
        bool hasHeadline = breakAt > 0;
        string part = parameter as string ?? "";
        return part switch
        {
            "Headline" => hasHeadline ? text[..breakAt] : "",
            "Body" => hasHeadline ? text[(breakAt + ParagraphBreak.Length)..] : text,
            _ => hasHeadline ? Visibility.Visible : Visibility.Collapsed,
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
