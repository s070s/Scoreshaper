using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App;

/// <summary>
/// The Tuner window (Tools, Strings and tuning): the note the microphone hears and how many cents it is from the nearest string of the track under the cursor (or from the nearest note in
/// Free tuning), on a needle bar from -50 to +50 that shows green within 5 cents; each string is a button that plays its note at A4 = 440 Hz and aims the Tuner at that string. The microphone is listened to on its own thread
/// (<see cref="MicrophoneListener"/>); a timer on the window's thread shows what it last heard, and the listening stops when the window closes. Without a microphone the strings still play.
/// </summary>
public partial class TunerWindow : Window
{
    private const int ShowEveryMilliseconds = 50;
    private const int QuietShowsBeforeListening = 6;
    private const double NeedleBarWidth = 400;
    private const double NeedleWidth = 4;
    private const string ListeningNote = "Play a string";
    private const string AimedStatus = "Tuning to this string";

    private readonly TunerState state;
    private readonly Action<byte[]> hear;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(ShowEveryMilliseconds) };
    private Action stopListening = () => { };
    private double heardHertz = double.NaN;
    private long heardAt;
    private string silenceHint = "";
    private string shownSilenceHint = "";
    private string? problemHeard;
    private string microphoneProblem = "";
    private int quietShows;
    private bool isLoading = true;
    private Button? markedButton;

    public TunerWindow(TunerState state, Action<byte[]> hear)
    {
        this.state = state;
        this.hear = hear;
        InitializeComponent();
        StringList.ItemsSource = state.Strings;
        UnheardText.Text = state.UnheardText;
        UnheardText.Visibility = UnheardText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        StringsChoice.IsEnabled = state.Strings.Count > 0;
        StringsChoice.IsChecked = !state.IsFree;
        FreeChoice.IsChecked = state.IsFree;
        isLoading = false;
        ShowNothing(ListeningNote);
        StartListening();
        Closed += OnClosed;
        Loaded += (sender, eventArgs) => (state.IsFree ? FreeChoice : StringsChoice).Focus();
    }

    private void StartListening()
    {
        var listener = new MicrophoneListener();
        stopListening = listener.Dispose;
        listener.PitchHeard += hertz =>
        {
            Volatile.Write(ref heardHertz, hertz ?? double.NaN);
            Volatile.Write(ref heardAt, Environment.TickCount64);
        };
        listener.SilenceHint += hint => Volatile.Write(ref silenceHint, hint);
        listener.Problem += sentence => Volatile.Write(ref problemHeard, sentence);
        microphoneProblem = listener.Start();
        if (microphoneProblem.Length > 0)
        {
            ShowNothing(MicrophoneProblems.BigText(microphoneProblem));
            MessageText.Text = microphoneProblem;
            return;
        }

        timer.Tick += OnTimerTick;
        timer.Start();
    }

    private void OnClosed(object? sender, EventArgs eventArgs)
    {
        timer.Stop();
        stopListening();
    }

    private void OnTimerTick(object? sender, EventArgs eventArgs)
    {
        if (Volatile.Read(ref problemHeard) is { } problem)
        {
            timer.Stop();
            stopListening();
            microphoneProblem = problem;
            ShowNothing(MicrophoneProblems.BigText(problem));
            MessageText.Text = problem;
            return;
        }

        ShowSilenceHint();
        if (state.IsOwnNoteSounding(TimeSpan.FromMilliseconds(Environment.TickCount64)))
        {
            ShowNothing(ListeningNote);
            state.HearNothing();
            return;
        }

        bool isStale = TunerState.IsStale(Volatile.Read(ref heardAt), Environment.TickCount64);
        double hertz = isStale ? double.NaN : Volatile.Read(ref heardHertz);
        if (double.IsNaN(hertz))
        {
            quietShows++;
            if (quietShows == QuietShowsBeforeListening)
            {
                ShowNothing(ListeningNote);
                state.HearNothing();
            }

            return;
        }

        quietShows = 0;
        TunerReading reading = state.Read(hertz);
        Show(reading);
        Speak(reading);
    }

    /// <summary>Puts the hint about a silent microphone in the message line, or takes it away, when it changes.</summary>
    private void ShowSilenceHint()
    {
        string hint = Volatile.Read(ref silenceHint);
        if (hint == shownSilenceHint)
        {
            return;
        }

        shownSilenceHint = hint;
        microphoneProblem = hint;
        MessageText.Text = hint;
    }

    private void Speak(TunerReading reading)
    {
        var now = TimeSpan.FromMilliseconds(Environment.TickCount64);
        if (state.SentenceToSay(reading, now) is { } sentence)
        {
            LiveText.SayAgain(SpokenText, sentence);
        }
    }

    private void Show(TunerReading reading)
    {
        var colour = (Brush)FindResource(reading.IsInTune ? "SystemFillColorSuccessBrush" : "TextFillColorPrimaryBrush");
        NoteText.Text = reading.Title;
        NoteText.Foreground = colour;
        CentsText.Text = reading.Words;
        Needle.Fill = reading.IsInTune ? colour : (Brush)FindResource("TextFillColorPrimaryBrush");
        Canvas.SetLeft(Needle, ((reading.NeedlePlace + TunerState.NeedleCents) / (2 * TunerState.NeedleCents) * NeedleBarWidth) - (NeedleWidth / 2));
        Needle.Visibility = Visibility.Visible;
    }

    /// <summary>Marks the button of the aimed string (none in automatic mode), so what the Tuner measures against is seen.</summary>
    private void Mark(Button? button)
    {
        markedButton?.ClearValue(StyleProperty);
        markedButton?.ClearValue(AutomationProperties.ItemStatusProperty);
        markedButton = state.Aimed is null ? null : button;
        if (markedButton is null)
        {
            return;
        }

        markedButton.Style = (Style)FindResource("AccentButtonStyle");
        AutomationProperties.SetItemStatus(markedButton, AimedStatus);
    }

    private void ShowNothing(string note)
    {
        NoteText.Text = note;
        NoteText.Foreground = (Brush)FindResource("TextFillColorPrimaryBrush");
        CentsText.Text = "";
        Needle.Visibility = Visibility.Hidden;
    }

    private void OnModeChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (!isLoading)
        {
            state.IsFree = FreeChoice.IsChecked == true;
            Mark(null);
        }
    }

    private void OnStringClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is not Button { DataContext: TunerString tuned } button)
        {
            return;
        }

        state.Aim(tuned);
        Mark(button);
        byte[]? bytes = state.ReferenceMidi(tuned);
        string sentence = bytes is null ? "This note cannot be played as sound here." : "";
        if (bytes is not null)
        {
            hear(bytes);
            state.NoteStarted(TimeSpan.FromMilliseconds(Environment.TickCount64));
        }

        MessageText.Text = sentence.Length > 0 ? sentence : microphoneProblem;
    }
}
