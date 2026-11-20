using System.Globalization;
using System.Windows.Data;

namespace GuitarProWizard.App;

/// <summary>Turns a count into the unit that follows it: " song" for 1, " songs" otherwise. The parameter names the unit (default "song").</summary>
public sealed class CountUnitConverter : IValueConverter
{
    private const string DefaultUnit = "song";

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string unit = parameter as string ?? DefaultUnit;
        return value is 1 ? $" {unit}" : $" {unit}s";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
