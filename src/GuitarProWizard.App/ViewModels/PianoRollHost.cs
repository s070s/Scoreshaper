using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>What the piano roll needs from the Editor that owns it: the current note length, editing, selecting, hearing, menus and keys. EditorViewModel is the host.</summary>
public interface IPianoRollHost
{
    /// <summary>The length of a note the Pencil adds by a click: the Editor's current note length, in ticks.</summary>
    int PencilTicks { get; }

    /// <summary>Applies an edit of the roll the way the Editor applies its own (undo, redraw, saved mark, backups) and selects the notes it placed. False when it was refused; the refusal is shown in the Editor's message line.</summary>
    bool ApplyRollEdit(IRollEditCommand command, bool cursorFollows = false);

    /// <summary>What the last edit of the roll said in the message line: its notice or warning, or why it was refused.</summary>
    string RollEditSentence { get; }

    /// <summary>The playing song leaves the cursor alone from now until the menu that opens next is closed.</summary>
    void HoldForMenu();

    /// <summary>The menu that is about to open takes over the hold and gives it back when it is closed; null when none was taken.</summary>
    IDisposable? TakeMenuHold();

    /// <summary>Runs an edit of another path of the Editor and, when it changed the song, tells the screen reader what it did to <paramref name="notes"/>.</summary>
    void SayEditedNotes(Action edit, Func<IReadOnlyList<SelectedItem>> notes, string did);

    /// <summary>Tells the screen reader which notes step entry placed (none = a rest), before the place the cursor went on to.</summary>
    void SayEnteredNotes(IReadOnlyList<SelectedItem> placed);

    /// <summary>Applies a velocity edit of the roll's lane as one undo step; the selection stays as it is. A refusal is shown in the Editor's message line.</summary>
    void ApplyRollVelocity(SetVelocitiesCommand command);

    /// <summary>Applies an edit of a pitch curve (a curve point of the Point tool, or a vibrato pulled up) as one undo step; the selection stays as it is. A refusal is shown in the Editor's message line.</summary>
    void ApplyRollCurve(IEditCommand command);

    /// <summary>The vibrato the Vibrato settings tool last kept (shape, speed, fade; its default before): a vibrato pulled up in the roll uses all of it but the depth (FR-G01).</summary>
    RollVibratoSettings VibratoSettings { get; }

    /// <summary>The velocity the Computer keyboard velocity tool last kept (100 before): the number its window shows, so the keys play at the shown value.</summary>
    int KeyboardVelocity { get; }

    /// <summary>The eye of a track in the roll's track list was clicked (FR-S07): the track is shown or hidden as its check box in the track strip does it; the active track stays shown. Nothing is edited, so no undo step.</summary>
    void ToggleTrackShownFromRoll(int track) { }

    /// <summary>Changes the Editor's selection, which the score shares.</summary>
    void SelectFromRoll(IReadOnlyList<SelectedItem> items, SelectionMode mode);

    void ClearSelectionFromRoll();

    /// <summary>A click on a faint note of another track (FR-S06): that track becomes the Editor's active track, the way the Active track box does it. Nothing is edited, so no undo step.</summary>
    void ActivateTrackFromRoll(int track);

    /// <summary>The roll moved the Editor's cursor to the other staff of the track: the Editor shows it there. The score is not scrolled, so the roll stays still under the mouse.</summary>
    void ShowCursorFromRoll();

    /// <summary>
    /// Plays the pitches together on the entry player with the sound of the track (the drum sounds of a drum view on MIDI channel 10), at <paramref name="velocity"/>
    /// or the usual preview loudness when null; only when "Hear notes while entering them" is on and nothing plays (FR-C09 to C13), unless <paramref name="isRequested"/> says the person asked to hear it (a click on the key column).
    /// </summary>
    void HearPitches(int track, IReadOnlyList<int> pitches, bool isDrums, int? velocity, long tick, bool isRequested = false);

    /// <summary>
    /// Plays the chord of Hear stamp chord on the entry player whatever "Hear notes while entering them" says, because it is an explicit request; "" when it sounds,
    /// else the sentence that says why not (the song is playing).
    /// </summary>
    string HearChord(int track, IReadOnlyList<int> pitches, long tick);

    /// <summary>Stops every sound at once: the song, and the notes of the entry player (FR-M16).</summary>
    void StopAllSound();

    /// <summary>The Editor's lines for a menu of the roll: the lines of a note (Delete, Copy, Cut, Paste, Select all, Tools) or of empty space (Paste, Select all).</summary>
    IReadOnlyList<MenuEntry> RollMenuEntries(bool onNote);

    /// <summary>A line of the Editor's own menu was chosen in a menu of the roll; the song plays on after a change made without a window.</summary>
    void RunRollMenu(MenuEntry entry);

    /// <summary>Shows a sentence in the Editor's message line (a key of the roll that could not do its job).</summary>
    void ShowMessage(string message);

    /// <summary>Shows a sentence in the same line that says something worked or is good to know, so it does not look like a failure.</summary>
    void ShowNotice(string message);

    /// <summary>What the message line shows now; "" when it is empty.</summary>
    string ShownMessage { get; }

    /// <summary>The Editor's own copied music (what Ctrl+V pastes in the score). A copy in the roll fills it too, so the score can paste it (FR-E12); null when nothing was copied.</summary>
    ClipboardContent? EditorClipboard { get; set; }

    /// <summary>Runs a registered tool (a key of the roll's scope, such as J for Join notes) the way its menu line does: its dialog, its undo step, its message.</summary>
    void RunTool(EditorAction action);

    /// <summary>Runs a tool of the ruler's bar tools like <see cref="RunTool"/>, with its dialog starting at this bar (counted from 0).</summary>
    void RunToolAtBar(EditorAction action, int bar);

    /// <summary>Runs one of the roll's own lines for a tool (Q: Quantize selected notes, Shift+Q: its settings, G and Shift+G for Strum) as the line of the note menu does.</summary>
    void RunRollTool(EditorAction action);

    /// <summary>
    /// A key the person really pressed while the roll has the keyboard (Space plays during a drag), with Alt, which a person's own key may use. False when
    /// it is not one of the Editor's keys. To run an action use <see cref="RunEditorAction"/>: its key may be another one.
    /// </summary>
    bool PressKey(string keyName, bool ctrl, bool shift, bool alt);

    /// <summary>True when the Editor's play line is drawn as the whole sounding bar, not a thin line (the Editor's setting, FR-M18).</summary>
    bool PlayLineIsBar { get; }

    /// <summary>The Editor's loop switch (F9) as the roll shows it.</summary>
    bool IsLooping { get; }

    /// <summary>A click on the ruler: the Editor's cursor (where playing starts) goes to the beat, and playing that goes on starts again there (FR-M04).</summary>
    void MovePlayPosition(BeatPosition position);

    /// <summary>
    /// The user scrolled the roll sideways by hand: the view stops following the play line until playing starts again (FR-M18), and in the split view the score
    /// scrolls to the bar now at the roll's left edge (FR-T02).
    /// </summary>
    void RollScrolledByHand(int firstVisibleBar);

    /// <summary>Asks for a song file, opens it and shows it in the piano roll alone (FR-T15).</summary>
    void OpenSongInRoll() { }

    /// <summary>Shows the piano roll for shaping a bend: when only the score shows, the score and the roll show together; a view with the roll in it stays.</summary>
    void ShowRollForShaping() { }

    /// <summary>Plays from the first beat of the bar (counted from 0) with the Editor's own play settings (FR-M09).</summary>
    void PlayFromBar(int bar);

    /// <summary>How loud the metronome and count-in click, in percent of the usual click; a change while playing is heard at once (FR-M12).</summary>
    int MetronomeVolumePercent { get; set; }

    /// <summary>Applies the tempo a tap tempo worked out as one undo step, the way the Editor applies its own Tempo (FR-M23).</summary>
    void ApplyRollTempo(TempoCommand command);

    /// <summary>Runs one of the Editor's own actions (the play actions, the cursor moves, Paste) as its key does, whatever key that is.</summary>
    void RunEditorAction(EditorAction action);

    /// <summary>Whether a play option (loop, metronome, count-in) is on, for the check mark of its menu line.</summary>
    bool IsPlayOptionOn(EditorAction action);

    /// <summary>
    /// Starts the song for a recording (FR-N06): from the cursor with the Editor's count-in and metronome (BR-GH13, BR-GH14), or, when it already plays, joins
    /// it where it is. Play is null, with a plain sentence, when the song cannot be played now (looping is on, nothing to play there).
    /// </summary>
    (RollRecordingPlay? Play, string Problem) PlayForRecording();

    /// <summary>Applies a finished take as one undo step (FR-N18), the way the Editor applies its own edits. False when it was refused (the Editor's message line says why).</summary>
    bool ApplyRollTake(RollRecordTakeCommand command);

    /// <summary>The last take that could not be written; a new take clears it.</summary>
    RollKeptTake KeptTake { get; }

    /// <summary>True while the Editor's page is shown (not another area of the app).</summary>
    bool IsPageShown { get; }

    /// <summary>True while no window is modal over the app.</summary>
    bool IsWindowInFront { get; }

    /// <summary>True while a take that was started in the score runs.</summary>
    bool IsScoreTakeRunning { get; }

    /// <summary>Ends the score's take and writes it, as Record chosen again does.</summary>
    void EndScoreTake();

    /// <summary>Keeps a refused take and says after the reason in the message line how to write it again.</summary>
    void KeepRefusedTake(RollRecordingResult result, AlphaTab.Model.Score song);

    /// <summary>True when the sounds still load: "Loading sounds…" shows, and <paramref name="record"/> runs when they are there.</summary>
    bool WaitsForSounds(Action record);
}

/// <summary>
/// Where a recording's music starts: the written tick, the song time of that tick in the sound, the song time heard at the moment the host answered (before
/// the start during a count-in) and the play speed in percent. The roll pairs the heard time with the device clock to know when the first beat comes.
/// <paramref name="PlayOrder"/> is how the song plays its bars (repeats), so a take lands in the written bars that sounded.
/// </summary>
public sealed record RollRecordingPlay(
    long StartTick, double StartMilliseconds, double HeardMilliseconds, int SpeedPercent, RollPlayOrder? PlayOrder = null, Func<double?>? PlaceBeforeSleep = null);

/// <summary>
/// One line of a menu of the roll: either a line of the Editor's own menu (<paramref name="Editor"/>, run by the Editor), or the roll's own line
/// (<paramref name="Run"/>), or a submenu (<paramref name="Children"/>). <paramref name="IsChecked"/> shows a check mark.
/// </summary>
public sealed record RollMenuLine(string Label, string Shortcut = "", bool? IsChecked = null, Action? Run = null, MenuEntry? Editor = null, IReadOnlyList<RollMenuLine>? Children = null, bool IsEnabled = true)
{
    public static RollMenuLine From(MenuEntry entry) =>
        new(entry.Label, entry.Shortcut, Editor: entry.Children is null ? entry : null, Children: entry.Children?.Select(From).ToList(), IsEnabled: entry.IsEnabled);
}

/// <summary>A faint note (or an erase mark) of a drag, or the selection box: a rectangle in the roll's DIPs.</summary>
public sealed record RollOverlayRect(System.Windows.Rect Area, bool IsErase);

/// <summary>The two flags of the ruler's loop, as x positions in the roll's DIPs; <paramref name="IsOn"/> is false while looping is switched off (drawn faint).</summary>
public sealed record RollLoopFlags(double StartX, double EndX, bool IsOn);

/// <summary>
/// What the roll shows over its picture for playing and for time: the play line or the whole sounding bar, the notes lit under the line, the time selection,
/// the loop flags and the start marker (where playing starts while nothing plays). All are rectangles or x positions in the roll's DIPs, already cut to the grid.
/// <paramref name="SelectedBars"/> are the bars the score shows selected (FR-T05), <paramref name="UnsureNotes"/> the notes the Audio add-on was unsure about (FR-L09)
/// and <paramref name="RecordedNotes"/> the notes of the take being recorded, which grow as they are played (FR-N16).
/// </summary>
public sealed record RollPlayMarks(
    System.Windows.Rect? Line, System.Windows.Rect? Band, IReadOnlyList<System.Windows.Rect> LitNotes, System.Windows.Rect? TimeBand, RollLoopFlags? Loop, double? StartMarkerX,
    IReadOnlyList<System.Windows.Rect>? SelectedBars = null, IReadOnlyList<System.Windows.Rect>? UnsureNotes = null, IReadOnlyList<System.Windows.Rect>? RecordedNotes = null)
{
    public static RollPlayMarks None { get; } = new(null, null, [], null, null, null);
}
