using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace GuitarProWizard.App;

/// <summary>Shows a page of All settings only while it is the chosen one: the value is the chosen page, the parameter this page's number.</summary>
public sealed class ShowWhenPageConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool isChosen = value is int chosen && int.TryParse(parameter as string, NumberStyles.None, CultureInfo.InvariantCulture, out int page) && chosen == page;
        return isChosen ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
