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
    private readonly Func<string, bool> askKeepFrets;
    private readonly Func<string, TuningKeep?> askCapo;
    private readonly Func<TuningWindowState, bool> showTuningWindow;
    private readonly Action hearNote;
    private readonly Func<string, bool> confirm;
    private readonly Func<string, EditResult> runTool;

    /// <param name="run">Runs a change on the song and shows the result (a refusal as a plain sentence).</param>
    /// <param name="askKeepFrets">Asks the capo or tuning question (the sound cannot be kept) and says whether to keep the frets instead.</param>
    /// <param name="showTuningWindow">Shows the tuning window and says whether Apply was pressed.</param>
    /// <param name="confirm">Asks a yes or no question before a change (a new instrument for a track with notes).</param>
    /// <param name="askCapo">Asks whether a new capo keeps the sound or the frets; null means cancel.</param>
    /// <param name="hearNote">Plays the note under the cursor after a change of its string, fret or length (when the "Hear notes while entering them" switch is on).</param>
    /// <param name="runTool">Opens the tool with this id of the Technique menu, for a mark that has a choice.</param>
    public EditorSidePanelViewModel(Action<Func<EditorSidePanel, EditResult>> run, Func<string, bool> askKeepFrets, Func<TuningWindowState, bool> showTuningWindow,
        Action hearNote, Func<string, bool> confirm, Func<string, TuningKeep?> askCapo, Func<string, EditResult> runTool)
    {
        this.runTool = runTool;
        this.askCapo = askCapo;
        this.confirm = confirm;
        this.run = run;
        this.askKeepFrets = askKeepFrets;
        this.showTuningWindow = showTuningWindow;
        this.hearNote = hearNote;
        NoteFields = [Field(PanelField.String, "String"), Field(PanelField.Fret, "Fret"), Field(PanelField.Pitch, "Pitch"), Field(PanelField.Octave, "Octave"), Field(PanelField.Length, "Length"), Field(PanelField.Velocity, "Velocity")];
        TrackFields = [Field(PanelField.TrackName, "Name"), Field(PanelField.Instrument, "Sound"), Field(PanelField.Tuning, "Tuning", isReadOnly: true), Field(PanelField.Capo, "Capo")];
        BarFields = [Field(PanelField.TimeSignature, "Time signature"), Field(PanelField.Key, "Key"), Field(PanelField.KeyQuality, "Major or minor"), Field(PanelField.Repeat, "Repeat"), Field(PanelField.RepeatPlays, "Plays"), Field(PanelField.Tempo, "Tempo")];
    }

    /// <summary>Raised when a click on a mark opens a field: the view puts the keyboard in its box.</summary>
    public event Action<PanelField>? FocusRequested;

    public IReadOnlyList<PanelFieldViewModel> NoteFields { get; }

    public IReadOnlyList<PanelFieldViewModel> TrackFields { get; }

    public IReadOnlyList<PanelFieldViewModel> BarFields { get; }

    [ObservableProperty]
    private string barText = "";

    /// <summary>The Technique drop-down: its closed text (the marks the note has) and its lines (every mark).</summary>
    [ObservableProperty]
    private string techniqueSummary = "";

    [ObservableProperty]
    private IReadOnlyList<TechniqueMarkViewModel> techniqueMarks = [];

    /// <summary>The free text of the beat under the cursor, shown as a read-only line.</summary>
    [ObservableProperty]
    private string beatText = "";

    /// <summary>The section marker of the bar under the cursor, shown as a read-only line.</summary>
    [ObservableProperty]
    private string sectionText = "";

    /// <summary>Shows the song's values (null when no song is open).</summary>
    public void Show(EditorSidePanel? source)
    {
        if (source is null)
        {
            return;
        }

        var fields = NoteFields.Concat(TrackFields).Concat(BarFields).ToList();
        foreach (var (field, read) in fields.Zip(source.Read(fields.Select(field => field.Field))))
        {
            field.Show(read.Value, read.Choices);
        }

        // The written key is told under the two key boxes, and the Key box says it to a screen reader.
        string writtenKey = source.WrittenKeyText;
        BarFields.Single(field => field.Field == PanelField.Key).HelpText = writtenKey;
        BarFields.Single(field => field.Field == PanelField.KeyQuality).LineBelow = writtenKey;

        // So is the note the staff shows, under the Pitch and Octave boxes.
        string writtenPitch = source.WrittenPitchText;
        NoteFields.Single(field => field.Field == PanelField.Pitch).HelpText = writtenPitch;
        var octaveBox = NoteFields.Single(field => field.Field == PanelField.Octave);
        octaveBox.HelpText = writtenPitch;
        octaveBox.LineBelow = writtenPitch;

        BarText = source.BarText;
        TechniqueSummary = source.TechniqueSummary();
        BeatText = source.BeatText;
        SectionText = source.SectionText;
        TechniqueMarks = [.. source.TechniqueMarks().Select(mark => new TechniqueMarkViewModel(mark.Name, mark.IsOn, ToggleTechnique))];
    }

    private void ToggleTechnique(string markName) => run(current => current.ToggleTechnique(markName, runTool));

    public void Focus(PanelField field) => FocusRequested?.Invoke(field);

    /// <summary>The Tuning row's Change button (and the track menu's Tuning): the tuning window, then the change through the Editor's history.</summary>
    [RelayCommand]
    private void ChangeTuning() => run(current => current.ChangeTuning(showTuningWindow, askKeepFrets));

    private PanelFieldViewModel Field(PanelField field, string label, bool isReadOnly = false) =>
        new(field, label, isReadOnly, (changed, text) => run(current => HearIfNote(changed, current.Set(changed, text, askKeepFrets, confirm, askCapo))));

    private EditResult HearIfNote(PanelField field, EditResult result)
    {
        if (result.Success && EditorSidePanel.IsNoteField(field))
        {
            hearNote();
        }

        return result;
    }
}
