using System.Globalization;
using System.Windows.Data;

namespace GuitarProWizard.App;

/// <summary>Turns true into false and false into true: a button takes no clicks while the pop-up it opens is open.</summary>
public sealed class ReversedConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
