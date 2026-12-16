using System.Globalization;
using System.Windows;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>Asks what a new song starts with: title, first instrument, key, time, pickup and tempo. The first choices are the defaults.</summary>
public partial class NewSongWindow : Window
{
    private readonly string defaultTitle;
    private readonly string transcriber;
    private readonly string copyright;

    /// <param name="transcriber">The Transcriber of the New song settings, written into the new song.</param>
    /// <param name="copyright">The Copyright of the New song settings, written into the new song.</param>
    public NewSongWindow(string defaultTitle, string transcriber, string copyright)
    {
        this.defaultTitle = defaultTitle;
        this.transcriber = transcriber;
        this.copyright = copyright;
        InitializeComponent();
        TitleBox.Text = defaultTitle;
        InstrumentBox.ItemsSource = NewSongChoices.Instruments;
        InstrumentBox.SelectedIndex = 0;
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

        if (!int.TryParse(PickupBox.Text, NumberStyles.None, CultureInfo.CurrentCulture, out int pickup))
        {
            ProblemText.Text = "Type the pickup as a number of sixteenth notes, for example 4, or 0 for none.";
            return;
        }

        var instrument = (InstrumentChoice)InstrumentBox.SelectedItem;
        var (beats, unit) = NewSongChoices.TimeSignatures[TimeBox.SelectedIndex];
        string title = string.IsNullOrWhiteSpace(TitleBox.Text) ? defaultTitle : TitleBox.Text.Trim();
        var result = EditorSongs.CreateEmpty(title, instrument.Family, instrument.Program, KeyBox.Pick.Key, KeyBox.Pick.IsMinor, beats, unit, tempo, transcriber, copyright, pickup);
        ProblemText.Text = result.Message;
        if (result.Song is not null)
        {
            Result = result;
            DialogResult = true;
        }
    }
}
