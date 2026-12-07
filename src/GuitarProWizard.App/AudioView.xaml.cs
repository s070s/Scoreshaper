using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.App.ViewModels;

namespace GuitarProWizard.App;

/// <summary>The Audio area of the window (see AudioView.xaml): looks for the add-on the first time it is shown.</summary>
public partial class AudioView : UserControl
{
    public AudioView()
    {
        InitializeComponent();
        IsVisibleChanged += OnVisibleChanged;
    }

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (IsVisible && DataContext is MainViewModel model)
        {
            model.Audio.Shown();
        }
    }
}
