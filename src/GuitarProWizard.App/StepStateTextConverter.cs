using System.Globalization;
using System.Windows.Data;
using GuitarProWizard.App.ViewModels;

namespace GuitarProWizard.App;

/// <summary>Turns a step's state into the plain words a screen reader says for it: "to do now", "not yet" or "done".</summary>
public sealed class StepStateTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        StepState.Active => "to do now",
        StepState.Done => "done",
        _ => "not yet",
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
