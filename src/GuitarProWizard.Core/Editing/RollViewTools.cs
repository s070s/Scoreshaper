using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What the piano roll does for its view commands (FR-M05, M07, M16, R16). The App's roll implements it and the window puts it on the
/// <see cref="EditorScreen"/>; each call changes what the roll shows or plays, never the song, and says "done" or why not in plain words.
/// </summary>
public interface IRollViewHost
{
    /// <summary>Loops the time selection of the roll's ruler (FR-M05, FR-M07).</summary>
    EditResult LoopTimeSelection();

    /// <summary>Takes the loop away (FR-M07).</summary>
    EditResult ClearLoop();

    /// <summary>Starts or ends the time selection at the beat of the cursor (the end takes the beat in) and selects no notes; the ruler's drag without a mouse.</summary>
    EditResult SetTimeSelectionEnd(bool isStart) => EditResult.Refused("The piano roll cannot select time here.");

    /// <summary>Makes the rows of the roll taller or lower.</summary>
    EditResult ChangeRowHeight(bool isTaller) => EditResult.Refused("The piano roll cannot change its rows here.");

    /// <summary>Makes the velocity lane taller or lower.</summary>
    EditResult ChangeLaneHeight(bool isTaller) => EditResult.Refused("The piano roll cannot change its lane here.");

    /// <summary>Stops every hanging note at once (FR-M16).</summary>
    EditResult StopAllSound();

    /// <summary>Hides the rows of a drum track that have no hits, or shows them again (FR-R16).</summary>
    EditResult ToggleHideEmptyDrumRows();

    /// <summary>Opens the list of the three likeliest keys of the notes, to pick one (FR-I05).</summary>
    EditResult ShowKeyGuesses();

    /// <summary>Opens the list of the notes outside the lit scale, with its Snap and Delete buttons (FR-I09); refused on a drum track.</summary>
    EditResult ShowOutOfScaleList();

    /// <summary>Folds the rows to the lit scale, or shows every row again (FR-I10).</summary>
    EditResult ToggleFoldToScale();

    /// <summary>Starts playing at the first beat of the bar (counted from 0) (FR-M09).</summary>
    EditResult PlayFromBar(int bar) => EditResult.Refused("The piano roll cannot play from a bar here.");

    /// <summary>Sets how loud the metronome and the count-in click, in percent of the usual click (FR-M12).</summary>
    EditResult SetMetronomeVolume(int percent) => EditResult.Refused("The piano roll cannot set the metronome here.");

    /// <summary>How loud the metronome clicks now, in percent; null when the roll does not say.</summary>
    int? MetronomeVolumePercent => null;

    /// <summary>One tap of the tap tempo (FR-M23): after two or more taps the tempo of the cursor's bar is set from their rhythm.</summary>
    EditResult TapTempo() => EditResult.Refused("The piano roll cannot take taps here.");

    /// <summary>Starts recording what is played on the MIDI keyboard into the active track, or stops and writes the take (FR-N06); the take is one undo step (FR-N18).</summary>
    EditResult ToggleRecording() => EditResult.Refused("The piano roll cannot record here.");

    /// <summary>Switches the computer keyboard as a piano on or off (FR-N01); the result says which.</summary>
    EditResult ToggleComputerKeyboard() => EditResult.Refused("The piano roll cannot play the computer keyboard here.");

    /// <summary>Switches the entering of played keys as notes at the cursor on or off (FR-N03).</summary>
    EditResult ToggleKeyboardEntry() => EditResult.Refused("The piano roll cannot enter notes from the keyboard here.");

    /// <summary>Sets the velocity of the notes of the computer keyboard (FR-N29).</summary>
    EditResult SetKeyboardVelocity(int velocity) => EditResult.Refused("The piano roll cannot set the keyboard's velocity here.");

    /// <summary>Asks for a MIDI file and merges its notes into the active track (FR-N22).</summary>
    EditResult MergeMidiFile() => EditResult.Refused("The piano roll cannot merge a MIDI file here.");

    /// <summary>Shows or hides the points of the pitch curves, so the curves can be read alone (FR-F14).</summary>
    EditResult ToggleCurvePoints() => EditResult.Refused("The piano roll cannot show or hide curve points here.");

    /// <summary>Lights the notes that carry one of the marks and dims the others; <see cref="RollMark.None"/> shows every note as usual (FR-Q31).</summary>
    EditResult HighlightTechnique(RollMark marks) => EditResult.Refused("The piano roll cannot highlight techniques here.");

    /// <summary>Switches the key column and the note names between the sounding pitch and the written pitch of a transposing instrument (FR-S11); the result says which.</summary>
    EditResult ToggleWrittenPitchRows() => EditResult.Refused("The piano roll cannot show written pitch here.");

    /// <summary>Colours the notes by the mode with these words (<see cref="RollNoteColours.Choices"/>): velocity, pitch, string or pitch bend (FR-K24, FR-Q02).</summary>
    EditResult SetNoteColourMode(string name) => EditResult.Refused("The piano roll cannot colour notes here.");

    /// <summary>Makes the lane panel show the kind with these words (<see cref="RollDynamicsLane.Choices"/>): the velocities or the written dynamics (FR-K06).</summary>
    EditResult SetLaneKind(string name) => EditResult.Refused("The piano roll cannot change its lane here.");

    /// <summary>The words of the colouring in force now (<see cref="RollNoteColours.Choices"/>), or "" when the roll does not say; the Colour notes by window starts with it.</summary>
    string NoteColourName => "";

    /// <summary>The words of the kind the lane shows now (<see cref="RollDynamicsLane.Choices"/>), or "" when the roll does not say; the Lane shows window starts with it.</summary>
    string LaneKindName => "";

    /// <summary>Opens the searchable list of the roll's keys and mouse gestures (FR-P11).</summary>
    EditResult ShowHelp() => EditResult.Refused("The piano roll cannot show its help here.");

    /// <summary>Asks for a song file, opens it and shows it in the piano roll alone (FR-T15).</summary>
    EditResult OpenSongInRoll() => EditResult.Refused("The piano roll cannot open a song here.");

    /// <summary>Plays the chord the Stamp would place where the mouse is in the roll (FR-B21), whether chord previews are on or off.</summary>
    EditResult HearStampChord() => EditResult.Refused("The piano roll cannot play a chord here.");

    /// <summary>Shows exactly these buttons (ids of <see cref="RollSideBar.Offered"/>) on the roll's side tool bar, and keeps the choice (FR-B27).</summary>
    EditResult SetSideBarButtons(IReadOnlyList<string> ids) => EditResult.Refused("The piano roll cannot show a side tool bar here.");

    /// <summary>Shows the roll (with the score above it when only the score showed), gives it the Point tool and opens it on the cursor, which is on the note to shape.</summary>
    EditResult ShapeBendInRoll() => EditResult.Refused("The piano roll cannot shape a bend here.");

    /// <summary>The stretch of time chosen on the roll's ruler (FR-M02), or null when none is; a host without a ruler has none.</summary>
    RollTimeRange? TimeSelection => null;

    /// <summary>Puts back the stretch of time that was chosen before a change that was only shown (<see cref="ToolTrial"/>).</summary>
    void RestoreTimeSelection(RollTimeRange? range) { }
}

/// <summary>
/// The piano roll's view commands as score tools (<see cref="EditorTools"/>), so the Tools menu and Find a tool (Ctrl+Q) list them next to the roll's
/// menu lines. They need only an open song, change no music and make no undo step. The roll does the work through <see cref="EditorScreen.RollView"/>;
/// without a roll they refuse and say so.
/// </summary>
public static class RollViewTools
{
    public const string ViewGroup = "Piano roll view";

    public const string PlaybackGroup = "Piano roll playback";

    public const string BarKey = "bar";
    public const string VolumeKey = "volume";
    public const string KeyboardVelocityKey = "keyboard-velocity";
    public const string KeyboardVelocityToolId = "computer-keyboard-velocity";
    public const string ColourByKey = "colour-by";
    public const string LaneShowsKey = "lane-shows";

    /// <summary>The one sentence every roll tool gives while the roll is hidden (the score shows).</summary>
    public static string ShowRollFirst => EditorKeys.WithKey("Show the piano roll first", EditorAction.SwitchPianoRoll) + ".";

    private static string NoRoll => ShowRollFirst;
    private const int MostBarNumber = 99999;

    /// <summary>The setting of Play from bar: the bar to start at, counted from 1 as the roll's ruler does.</summary>
    public static IReadOnlyList<ToolField> BarFields { get; } = [ToolField.Number(BarKey, "Bar", 1, 1, MostBarNumber)];

    /// <summary>The setting of Metronome volume: percent of the usual click; 0 is silent.</summary>
    public static IReadOnlyList<ToolField> VolumeFields { get; } =
        [ToolField.Number(VolumeKey, "Volume (%)", ClickTrack.LoudestVolumePercent, ClickTrack.SilentVolumePercent, ClickTrack.LoudestVolumePercent)];

    /// <summary>The setting of Computer keyboard velocity: how hard the keyboard's notes are played, 1 to 127.</summary>
    public static IReadOnlyList<ToolField> KeyboardVelocityFields { get; } =
        [ToolField.Number(KeyboardVelocityKey, "Velocity", RollComputerKeyboard.DefaultVelocity, NotePerformance.MinVelocity, NotePerformance.MaxVelocity)];

    /// <summary>The setting of Colour notes by: what decides the colour of a note; Velocity to begin with (FR-K24).</summary>
    public static IReadOnlyList<ToolField> ColourByFields { get; } =
        [ToolField.Choice(ColourByKey, "Colour by", RollNoteColours.NameOf(RollNoteColours.Default), RollNoteColours.Choices.Select(choice => choice.Name).ToArray()).NamesAreData()];

    /// <summary>The setting of Lane shows: the velocities of the notes, or their written dynamics (FR-K06).</summary>
    public static IReadOnlyList<ToolField> LaneShowsFields { get; } =
        [ToolField.Choice(LaneShowsKey, "Lane shows", RollDynamicsLane.NameOf(RollDynamicsLane.Default), RollDynamicsLane.Choices.Select(choice => choice.Name).ToArray()).NamesAreData()];

    public static EditResult LoopTimeSelection(EditorScreen screen, ToolValues values) => Run(screen, host => host.LoopTimeSelection());

    public static EditResult ClearLoop(EditorScreen screen, ToolValues values) => Run(screen, host => host.ClearLoop());

    public static EditResult TimeSelectionStartsHere(EditorScreen screen, ToolValues values) => Run(screen, host => host.SetTimeSelectionEnd(isStart: true));

    public static EditResult TimeSelectionEndsHere(EditorScreen screen, ToolValues values) => Run(screen, host => host.SetTimeSelectionEnd(isStart: false));

    public static EditResult TallerRows(EditorScreen screen, ToolValues values) => Run(screen, host => host.ChangeRowHeight(isTaller: true));

    public static EditResult LowerRows(EditorScreen screen, ToolValues values) => Run(screen, host => host.ChangeRowHeight(isTaller: false));

    public static EditResult TallerVelocityLane(EditorScreen screen, ToolValues values) => Run(screen, host => host.ChangeLaneHeight(isTaller: true));

    public static EditResult LowerVelocityLane(EditorScreen screen, ToolValues values) => Run(screen, host => host.ChangeLaneHeight(isTaller: false));

    public static EditResult StopAllSound(EditorScreen screen, ToolValues values) => Run(screen, host => host.StopAllSound());

    public static EditResult HideEmptyDrumRows(EditorScreen screen, ToolValues values) => Run(screen, host => host.ToggleHideEmptyDrumRows());

    public static EditResult ShowKeyGuesses(EditorScreen screen, ToolValues values) => Run(screen, host => host.ShowKeyGuesses());

    public static EditResult ShowOutOfScaleList(EditorScreen screen, ToolValues values) => Run(screen, host => host.ShowOutOfScaleList());

    public static EditResult ToggleFoldToScale(EditorScreen screen, ToolValues values) => Run(screen, host => host.ToggleFoldToScale());

    public static EditResult PlayFromBar(EditorScreen screen, ToolValues values)
    {
        int typedBar = values.Int(BarKey);
        string problem = RollPlaybackRules.BarProblem(typedBar, screen.Score.MasterBars.Count);
        return problem.Length > 0 ? EditResult.Refused(problem) : Run(screen, host => host.PlayFromBar(typedBar - 1));
    }

    public static EditResult SetMetronomeVolume(EditorScreen screen, ToolValues values) => Run(screen, host => host.SetMetronomeVolume(values.Int(VolumeKey)));

    public static EditResult TapTempo(EditorScreen screen, ToolValues values) => Run(screen, host => host.TapTempo());

    /// <summary>FR-N06: arms or stops recording. BR-GH33 (no song, no recording) holds because the tool needs a song: its menu line and Find a tool entry are off without one.</summary>
    public static EditResult ToggleRecording(EditorScreen screen, ToolValues values) => Run(screen, host => host.ToggleRecording());

    public static EditResult ToggleComputerKeyboard(EditorScreen screen, ToolValues values) => Run(screen, host => host.ToggleComputerKeyboard());

    public static EditResult ToggleKeyboardEntry(EditorScreen screen, ToolValues values) => Run(screen, host => host.ToggleKeyboardEntry());

    public static EditResult SetKeyboardVelocity(EditorScreen screen, ToolValues values) => Run(screen, host => host.SetKeyboardVelocity(values.Int(KeyboardVelocityKey)));

    public static EditResult MergeMidiFile(EditorScreen screen, ToolValues values) => Run(screen, host => host.MergeMidiFile());

    public static EditResult ToggleCurvePoints(EditorScreen screen, ToolValues values) => Run(screen, host => host.ToggleCurvePoints());

    public static EditResult ShowHelp(EditorScreen screen, ToolValues values) => Run(screen, host => host.ShowHelp());

    public static EditResult OpenSongInRoll(EditorScreen screen, ToolValues values) => Run(screen, host => host.OpenSongInRoll());

    public static EditResult HearStampChord(EditorScreen screen, ToolValues values) => Run(screen, host => host.HearStampChord());

    public static EditResult SetSideBarButtons(EditorScreen screen, ToolValues values) => Run(screen, host => host.SetSideBarButtons(RollSideBar.IdsFrom(values)));

    public static EditResult ToggleWrittenPitchRows(EditorScreen screen, ToolValues values) => Run(screen, host => host.ToggleWrittenPitchRows());

    /// <summary>The window opens on the colouring in force, which the roll's right-click menu may have changed since the window was last confirmed.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartColourBy(EditorScreen screen) =>
        screen.RollView is { NoteColourName: { Length: > 0 } name } ? [(ColourByKey, name)] : [];

    /// <summary>The window opens on the kind the lane shows now, which the roll's right-click menu may have changed since the window was last confirmed.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartLaneShows(EditorScreen screen) =>
        screen.RollView is { LaneKindName: { Length: > 0 } name } ? [(LaneShowsKey, name)] : [];

    /// <summary>The window opens on the volume in force, which the Metronome volume menu may have changed since the window was last confirmed.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartMetronomeVolume(EditorScreen screen) =>
        screen.RollView?.MetronomeVolumePercent is { } percent ? [(VolumeKey, percent.ToString(System.Globalization.CultureInfo.InvariantCulture))] : [];

    public static EditResult SetNoteColourMode(EditorScreen screen, ToolValues values) => Run(screen, host => host.SetNoteColourMode(values.Text(ColourByKey)));

    public static EditResult SetLaneKind(EditorScreen screen, ToolValues values) => Run(screen, host => host.SetLaneKind(values.Text(LaneShowsKey)));

    private static EditResult Run(EditorScreen screen, Func<IRollViewHost, EditResult> action) =>
        screen.RollView is { } host ? action(host) : EditResult.Refused(NoRoll);
}
