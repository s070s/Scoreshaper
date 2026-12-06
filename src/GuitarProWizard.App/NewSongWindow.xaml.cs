using System.Globalization;
using System.Windows;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>Asks what a new song starts with: title, first instrument, key, time and tempo. The first choices are the defaults.</summary>
public partial class NewSongWindow : Window
{
    private readonly string defaultTitle;

    public NewSongWindow(string defaultTitle)
    {
        this.defaultTitle = defaultTitle;
        InitializeComponent();
        TitleBox.Text = defaultTitle;
        InstrumentBox.ItemsSource = NewSongChoices.Instruments;
        InstrumentBox.SelectedIndex = 0;
        KeyBox.ItemsSource = NewSongChoices.Keys.Select(key => key.Text).ToList();
        KeyBox.SelectedIndex = 0;
        TimeBox.ItemsSource = NewSongChoices.TimeSignatures.Select(NewSongChoices.TimeSignatureText).ToList();
        TimeBox.SelectedIndex = 0;
        TempoBox.Text = EditorSongs.DefaultTempo.ToString(CultureInfo.CurrentCulture);
        Loaded += (sender, eventArgs) => TitleBox.SelectAll();
        Loaded += (sender, eventArgs) => TitleBox.Focus();
    }

    /// <summary>The new song once the musician pressed Create; null after Cancel.</summary>
    public EditorSongResult? Result { get; private set; }

    private void OnCreateClick(object sender, RoutedEventArgs eventArgs)
    {
        if (!double.TryParse(TempoBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double tempo))
        {
            ProblemText.Text = "Type the tempo as a number, for example 120.";
            return;
        }

        var instrument = (InstrumentChoice)InstrumentBox.SelectedItem;
        var (beats, unit) = NewSongChoices.TimeSignatures[TimeBox.SelectedIndex];
        string title = string.IsNullOrWhiteSpace(TitleBox.Text) ? defaultTitle : TitleBox.Text.Trim();
        var result = EditorSongs.CreateEmpty(title, instrument.Family, instrument.Program, NewSongChoices.Keys[KeyBox.SelectedIndex], MinorBox.IsChecked == true, beats, unit, tempo);
        ProblemText.Text = result.Message;
        if (result.Song is not null)
        {
            Result = result;
            DialogResult = true;
        }
    }
}
