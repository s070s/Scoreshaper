using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The Editor's side panel: the fields of this note, the track and the bar under the cursor (EditorSidePanel holds the
/// logic), and the buttons that step to the bar before and after. A changed value runs its command through the Editor.
/// </summary>
public sealed partial class EditorSidePanelViewModel : ObservableObject
{
    private readonly Action<Func<EditorSidePanel, EditResult>> run;
    private readonly Action<int> stepBar;
    private readonly Func<string, bool> askKeepFrets;
    private readonly Func<TuningWindowState, bool> showTuningWindow;
    private readonly Action hearNote;
    private readonly Func<string, bool> confirm;

    /// <param name="run">Runs a change on the song and shows the result (a refusal as a plain sentence).</param>
    /// <param name="stepBar">Moves the cursor to the bar before (-1) or after (+1).</param>
    /// <param name="askKeepFrets">Asks the capo or tuning question (the sound cannot be kept) and says whether to keep the frets instead.</param>
    /// <param name="showTuningWindow">Shows the tuning window and says whether Apply was pressed.</param>
    /// <param name="confirm">Asks a yes or no question before a change (a new instrument for a track with notes).</param>
    /// <param name="hearNote">Plays the note under the cursor after a change of its string, fret or length (when the "Hear notes as I enter them" switch is on).</param>
    public EditorSidePanelViewModel(Action<Func<EditorSidePanel, EditResult>> run, Action<int> stepBar, Func<string, bool> askKeepFrets, Func<TuningWindowState, bool> showTuningWindow,
        Action hearNote, Func<string, bool> confirm)
    {
        this.confirm = confirm;
        this.run = run;
        this.stepBar = stepBar;
        this.askKeepFrets = askKeepFrets;
        this.showTuningWindow = showTuningWindow;
        this.hearNote = hearNote;
        NoteFields = [Field(PanelField.String, "String"), Field(PanelField.Fret, "Fret"), Field(PanelField.Pitch, "Pitch"), Field(PanelField.Octave, "Octave"), Field(PanelField.Length, "Length"), Field(PanelField.Velocity, "Velocity")];
        TrackFields = [Field(PanelField.TrackName, "Name"), Field(PanelField.Instrument, "Instrument"), Field(PanelField.Tuning, "Tuning", isReadOnly: true), Field(PanelField.Capo, "Capo")];
        BarFields = [Field(PanelField.TimeSignature, "Time signature"), Field(PanelField.Key, "Key"), Field(PanelField.KeyQuality, "Major/minor"), Field(PanelField.Repeat, "Repeat"), Field(PanelField.Tempo, "Tempo")];
    }

    /// <summary>Raised when a click on a mark opens a field: the view puts the keyboard in its box.</summary>
    public event Action<PanelField>? FocusRequested;

    public IReadOnlyList<PanelFieldViewModel> NoteFields { get; }

    public IReadOnlyList<PanelFieldViewModel> TrackFields { get; }

    public IReadOnlyList<PanelFieldViewModel> BarFields { get; }

    [ObservableProperty]
    private string barText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviousBarCommand))]
    private bool hasPreviousBar;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextBarCommand))]
    private bool hasNextBar;

    /// <summary>Shows the song's values (null when no song is open).</summary>
    public void Show(EditorSidePanel? source)
    {
        if (source is null)
        {
            return;
        }

        foreach (var field in NoteFields.Concat(TrackFields).Concat(BarFields))
        {
            field.Show(source.Value(field.Field), source.Choices(field.Field));
        }

        BarText = source.BarText;
        HasPreviousBar = source.HasPreviousBar;
        HasNextBar = source.HasNextBar;
    }

    public void Focus(PanelField field) => FocusRequested?.Invoke(field);

    [RelayCommand(CanExecute = nameof(HasPreviousBar))]
    private void PreviousBar() => stepBar(-1);

    [RelayCommand(CanExecute = nameof(HasNextBar))]
    private void NextBar() => stepBar(1);

    /// <summary>The Tuning row's Change button (and the track menu's Tuning): the tuning window, then the change through the Editor's history.</summary>
    [RelayCommand]
    private void ChangeTuning() => run(current => current.ChangeTuning(showTuningWindow, askKeepFrets));

    private PanelFieldViewModel Field(PanelField field, string label, bool isReadOnly = false) =>
        new(field, label, isReadOnly, (changed, text) => run(current => HearIfNote(changed, current.Set(changed, text, askKeepFrets, confirm))));

    private EditResult HearIfNote(PanelField field, EditResult result)
    {
        if (result.Success && EditorSidePanel.IsNoteField(field))
        {
            hearNote();
        }

        return result;
    }
}
