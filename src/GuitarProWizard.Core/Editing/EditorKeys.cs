using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a key of the Editor does. <see cref="EditorKeyActions"/> runs each one.</summary>
public enum EditorAction
{
    Fret,
    Letter,
    EnterNote,
    ShorterNote,
    LongerNote,
    Rest,
    Dot,
    Triplet,
    Tie,
    SplitNote,
    JoinNotes,
    HalveLengths,
    DoubleLengths,
    DoubleDot,
    Quintuplet,
    Sextuplet,
    Septuplet,
    ClearBar,
    InsertMode,
    PreviousBeat,
    NextBeat,
    Up,
    Down,
    OctaveUp,
    OctaveDown,
    SwitchStaff,
    BarStart,
    BarEnd,
    SongStart,
    SongEnd,
    PageUp,
    PageDown,
    GoToBar,
    ExtendLeft,
    ExtendRight,
    SelectAll,
    Undo,
    Redo,
    Copy,
    Cut,
    Paste,
    Delete,
    OpenSong,
    Save,
    ContextMenu,
    PlayPause,
    StopPlay,
    PreviousBar,
    NextBar,
    RenameSong,
    NextToCheck,
    PreviousTrack,
    NextTrack,
    NewSong,
    SaveAs,
    SaveCopy,
    CloseSong,
    DeleteSong,
    ShowInFolder,
    Print,
    SelectBar,
    InsertBar,
    InsertBarAfter,
    DeleteBar,
    Ending,
    TimeSignature,
    KeySignature,
    Tempo,
    Repeat,
    SpellSharp,
    SpellFlat,
    SpellNatural,
    SpellAutomatic,
    ZoomIn,
    ZoomOut,
    ToggleLayout,
    ToggleFiles,
    ToggleDetails,
    ToggleFullScreen,
    Follow,
    PreviousToCheck,
    KeepUnsure,
    DeleteUnsure,
    AcceptAllUnsure,
    CheckBarLengths,
    CheckSong,
    SelectionMode,
    ClearSelection,
    InvertSelection,
    SelectByPitch,
    SelectByCriteria,
    SelectOddEven,
    SelectAlternating,
    SelectWithOffset,
    RemapScale,
    RemapPitches,
    TransposeDiatonically,
    Transpose,
    InvertIntervals,
    ReversePitchOnly,
    Retrograde,
    RetrogradeInversion,
    RotatePitches,
    ChordBuilder,
    Harmonize,
    ChangeVelocity,
    SetVelocity,
    IncreaseVelocity,
    DecreaseVelocity,
    VelocityBy,
    RampVelocity,
    CompressVelocity,
    Humanize,
    Randomize,
    Arpeggio,
    Strum,
    Trill,
    Tremolo,
    Slides,
    Quantize,
    Swing,
    Displace,
    Bend,
    BendRamp,
    HalfDouble,
    MapSubdivision,
    PatternLibrary,
    RandomPattern,
    EuclidPattern,
    Ostinato,
    Polymeter,
    Polyrhythm,
    ChordProgression,
    Tuning,
    PitchRange,
    Keyswitch,
    ChangeDurations,
    RemoveOverlap,
    LengthenGaps,
    CloseGaps,
    Soloize,
    SplitNotes,
    ArrangeBars,
    FillRests,
    RepeatSelected,
    RepeatLast,
    NewTrack,
    NewPart,
    ToggleFretboard,
    TogglePercussion,
    ToggleMixer,
    FindTool,
    AddTrack,
    PlaySelection,
    ToggleLoop,
    ToggleMetronome,
    ToggleCountIn,
    SlowerPlay,
    FasterPlay,
    LoopBars,
    ClearBarLoop,
    SpeedTrainer,
    SwitchPianoRoll,
    SplitPianoRoll,
    RollPencil,
    RollSelect,
    RollErase,
    RollZoomFit,
    RollUp,
    RollDown,
    RollLeft,
    RollRight,
    RollBeatLeft,
    RollBeatRight,
    RollDelete,
    RollCancel,
    RollInsertNote,
    DuplicateAfter,
    JoinRollNotes,
    SetPitch,
    SplitAtGrid,
    Legato,
    ShortenOverlaps,
    SetLength,
    RemoveDuplicates,
    SelectUnderneath,
    RollStamp,
    RollStampPlace,
    RollCut,
    RollBrush,
    BuildChord,
    ChangeStringUp,
    ChangeStringDown,
    MoveToString,
    SetFret,
    HammerPullOff,
    PalmMute,
    LetRing,
    DeadNote,
    RollSlide,
    TieToNext,
    Untie,
    LoopTimeSelection,
    ClearLoop,
    TimeSelectionStartsHere,
    TimeSelectionEndsHere,
    TallerRows,
    LowerRows,
    TallerVelocityLane,
    LowerVelocityLane,
    StopAllSound,
    HideEmptyDrumRows,
    RollQuantize,
    RollQuantizeSettings,
    RollStrum,
    RollStrumSettings,
    DuplicateBefore,
    DuplicateIntoTimeSelection,
    FlipUpsideDown,
    FlipBackToFront,
    StretchToTempo,
    ExactTimingNudge,
    FixedLengthPercent,
    ShortenBy,
    LengthenBy,
    RollShortenBy,
    RollLengthenBy,
    KeyGuesses,
    OutOfScaleNotes,
    FoldToScale,
    ChopNotes,
    GrooveAndSwing,
    AddGraceNote,
    PlayFromBar,
    MetronomeVolume,
    TapTempo,
    RollOctaveDown,
    RollOctaveUp,
    ComputerKeyboardPiano,
    ComputerKeyboardStepEntry,
    ComputerKeyboardVelocity,
    MergeMidi,
    ToggleCurvePoints,
    RollPoint,
    RemoveBends,
    BentToPlain,
    CopyCurve,
    RampNote,
    ApplyBendPreset,
    TensionCurve,
    VibratoQuick,
    VibratoSettings,
    DeleteVibrato,
    ExportSelectionMidi,
    NaturalHarmonic,
    OtherHarmonics,
    RollTapping,
    RollTremoloPicking,
    RollTrill,
    RollAccent,
    RollStaccato,
    PickStroke,
    SlapAndPop,
    ShowOnlyTechnique,
    FillDrumRow,
    Flam,
    DrumRoll,
    HiHatState,
    RimShot,
    SetSustainPedal,
    RemoveSustainPedal,
    MoveToTrack,
    WrittenPitchRows,
    GhostNote,
    CopyLaneValues,
    PasteLaneValues,
    NoteColourBy,
    LaneShows,
    TimeSignatureFromBar,
    KeySignatureFromBar,
    InsertBarsFromRuler,
    DeleteBarsFromRuler,
    RollHelp,
    OpenSongInRoll,
    HearStampChord,
    ArpeggioLast,
    SideBarButtons,
    RecordWhilePlaying,
    ClearTechniques,
    VibratoMark,
    Harmonic,
    ShiftSlide,
    LegatoSlide,
    SlideInFromBelow,
    SlideInFromAbove,
    SlideOutDown,
    SlideOutUp,
    NoSlide,
    TremoloPickingLast,
    AccentMark,
    HeavyAccentMark,
    StaccatoMark,
    TenutoMark,
    GraceNotes,
    Fingering,
    WhammyBar,
    Golpe,
    Rasgueado,
    WahPedal,
    BarreLine,
    StringNumber,
    Dynamic,
    Crescendo,
    Diminuendo,
    Slur,
    Fermata,
    Octave8va,
    Octave15ma,
    ShowAccidental,
    GuitarBend,
    ShapeBendInRoll,
    SongInformation,
    BeatText,
    Section,
    PreviousSection,
    NextSection,
    Jump,
    DuplicateSection,
    RenumberMarkers,
    ChordName,
    NameFromNotes,
    ChordBox,
    Lyrics,
    AddVoice,
    RemoveVoice,
    ActiveVoice,
    MoveToVoice1,
    MoveToVoice2,
    MoveToVoice3,
    MoveToVoice4,
    CopyVoice,
    DeleteEmptyRests,
    SplitIntoVoices,
    MergeTracksAsVoices,
    MergeVoices,
    SplitIntoTracks,
    JoinBars,
    SplitBar,
    Refret,
    TechniqueOverRange,
    ClearPlayback,
    DoubleStaff,
    TrackClef,
    ChangeClef,
    ChangeInstrument,
    SoundChange,
    WrittenPitch,
    PickupBar,
    Barline,
    TempoRamp,
    TempoChanges,
    BarNumbers,
    BarsPerLine,
    StaffNames,
    OtherTuplet,
    StemAuto,
    StemUp,
    StemDown,
    BeamBreak,
    BeamReset,
    MakeSlashes,
    BackToNotes,
    CleanUp,
    FindScale,
    ChordLibrary,
    Tuner,

    /// <summary>The piano roll scrolls back, or on, by the width it shows.</summary>
    RollScrollBack,
    RollScrollOn,
}

/// <summary>Where a key works: in the whole Editor, or only while the piano roll has the keyboard (there it wins over an Editor key of the same name).</summary>
public enum EditorKeyScope
{
    Editor,
    Roll,
}

/// <summary>One row of the key list: the key (or a range such as 0-9 or 1-4), whether Ctrl or Shift is held, what it does, its group and its words. <paramref name="Scope"/> says where it works; a row without one is the Editor's.</summary>
public sealed record EditorKey(string Keys, bool Ctrl, bool Shift, EditorAction Action, string Group, string Words, EditorKeyScope Scope = EditorKeyScope.Editor, bool Alt = false);

/// <summary>
/// ScoreShaper's own key list for the Editor (UX-PROPOSAL 3.5): the one place that says which key does what. The window
/// looks a pressed key up here, the tooltips and the shortcuts window take their key words from here, and the tests check
/// that no key is used twice. Key names are the ones of WPF's Key (Left, PageUp, D5, OemMinus, ...).
/// </summary>
public static class EditorKeys
{
    private const string NotesGroup = "Notes";
    private const string MoveGroup = "Move";
    private const string SelectGroup = "Select";
    private const string EditGroup = "Edit";
    private const string PlayGroup = "Play";
    private const string FileGroup = "File";
    internal const string BarGroup = "Bar";
    private const string ViewGroup = "View";
    private const string CheckGroup = "Check";
    private const string TrackGroup = "Track";

    /// <summary>The heading of the piano roll's keys in the shortcuts window and the guide (BR-GI32).</summary>
    public const string RollGroup = "Piano roll";

    /// <summary>
    /// The key of a row for an action that has no key (it is run from its menu line or button): not the name of any key, so no key press finds it.
    /// A tool row adds its action's name, so no two rows share a key.
    /// </summary>
    public const string NoKey = "NoKey";

    /// <summary>
    /// Whether a key pressed while a note is dragged in the piano roll is taken, so no command changes the song under the drag. A lone Shift, Ctrl, Alt
    /// or Windows key and anything with Alt (Alt+F4, the menu letters) go on.
    /// </summary>
    public static bool IsHeldBackByADrag(string keyName, bool alt) => !alt && !EditorKeyBindings.IsModifierKey(keyName);

    /// <summary>The keys the Editor window runs itself (files, bars, views, checking): they work from any part of the Editor, not only the music.</summary>
    private static readonly HashSet<EditorAction> RunByWindow =
    [
        EditorAction.NewSong, EditorAction.SaveAs, EditorAction.SaveCopy, EditorAction.CloseSong, EditorAction.DeleteSong, EditorAction.ShowInFolder, EditorAction.Print,
        EditorAction.SelectBar, EditorAction.InsertBar, EditorAction.InsertBarAfter, EditorAction.DeleteBar, EditorAction.Ending, EditorAction.TimeSignature, EditorAction.KeySignature,
        EditorAction.Tempo, EditorAction.Repeat, EditorAction.SpellSharp, EditorAction.SpellFlat, EditorAction.SpellNatural, EditorAction.SpellAutomatic,
        EditorAction.ZoomIn, EditorAction.ZoomOut, EditorAction.ToggleLayout, EditorAction.ToggleFiles, EditorAction.ToggleDetails, EditorAction.ToggleFullScreen, EditorAction.Follow,
        EditorAction.NextToCheck, EditorAction.PreviousToCheck, EditorAction.KeepUnsure, EditorAction.DeleteUnsure, EditorAction.AcceptAllUnsure,
        EditorAction.CheckBarLengths, EditorAction.CheckSong,
        EditorAction.ToggleFretboard, EditorAction.TogglePercussion, EditorAction.ToggleMixer, EditorAction.FindTool, EditorAction.AddTrack, EditorAction.SelectAlternating,
        EditorAction.PlaySelection, EditorAction.ToggleLoop, EditorAction.ToggleMetronome, EditorAction.ToggleCountIn, EditorAction.SlowerPlay, EditorAction.FasterPlay,
        EditorAction.LoopBars, EditorAction.ClearBarLoop, EditorAction.SpeedTrainer,
        EditorAction.SwitchPianoRoll, EditorAction.SplitPianoRoll,
    ];

    private static readonly EditorKey[] BaseRows =
    [
        new("0-9", false, false, EditorAction.Fret, NotesGroup, "Fret on the string"),
        new("1-4", true, false, EditorAction.ActiveVoice, NotesGroup, "Choose the voice typing goes to (voice 1 to 4)", Alt: true),
        new("Enter", false, false, EditorAction.EnterNote, NotesGroup, "Note at the cursor's line or space on the staff"),
        new("+", false, false, EditorAction.ShorterNote, NotesGroup, "Shorter note"),
        new("-", false, false, EditorAction.LongerNote, NotesGroup, "Longer note"),
        new("R", false, false, EditorAction.Rest, NotesGroup, "Rest"),
        new(".", false, false, EditorAction.Dot, NotesGroup, "Dot"),
        new("T", false, false, EditorAction.Triplet, NotesGroup, "Triplet"),
        new("L", false, false, EditorAction.Tie, NotesGroup, "Tie"),
        new("S", false, false, EditorAction.SplitNote, NotesGroup, "Split the note into two of half the length"),
        new("J", false, false, EditorAction.JoinNotes, NotesGroup, "Join the notes in a row into one; the piano roll's twin is Join notes"),
        new("H", false, false, EditorAction.HalveLengths, NotesGroup, "Halve the length of every selected note"),
        new("H", false, true, EditorAction.DoubleLengths, NotesGroup, "Double the length of every selected note"),
        new(".", true, false, EditorAction.DoubleDot, NotesGroup, "Double dot"),
        new("5", false, true, EditorAction.Quintuplet, NotesGroup, "Quintuplet: five in the time of four"),
        new("6", false, true, EditorAction.Sextuplet, NotesGroup, "Sextuplet: six in the time of four"),
        new("7", false, true, EditorAction.Septuplet, NotesGroup, "Septuplet: seven in the time of four"),
        new("Insert", false, false, EditorAction.InsertMode, NotesGroup, "Insert mode on or off"),
        new("Left", false, false, EditorAction.PreviousBeat, MoveGroup, "Previous beat"),
        new("Right", false, false, EditorAction.NextBeat, MoveGroup, "Next beat"),
        new("Up", false, false, EditorAction.Up, MoveGroup, "String up, or higher note on the staff"),
        new("Down", false, false, EditorAction.Down, MoveGroup, "String down, or lower note on the staff"),
        new("Up", true, true, EditorAction.OctaveUp, MoveGroup, "An octave higher on the staff"),
        new("Down", true, true, EditorAction.OctaveDown, MoveGroup, "An octave lower on the staff"),
        new("Tab", false, false, EditorAction.SwitchStaff, MoveGroup, "Typing goes to the tab or the staff"),
        new("Tab", false, true, EditorAction.SwitchStaff, MoveGroup, "Typing goes to the tab or the staff"),
        new("Up", true, false, EditorAction.PreviousTrack, TrackGroup, "Previous track"),
        new("Down", true, false, EditorAction.NextTrack, TrackGroup, "Next track"),
        new("Home", false, false, EditorAction.BarStart, MoveGroup, "Start of the bar"),
        new("End", false, false, EditorAction.BarEnd, MoveGroup, "End of the bar"),
        new("Home", true, false, EditorAction.SongStart, MoveGroup, "Start of song"),
        new("End", true, false, EditorAction.SongEnd, MoveGroup, "End of song"),
        new("PageUp", false, false, EditorAction.PageUp, MoveGroup, "Page up"),
        new("PageDown", false, false, EditorAction.PageDown, MoveGroup, "Page down"),
        new("G", true, false, EditorAction.GoToBar, MoveGroup, "Go to a bar, or to a section by its letter or name"),
        new("Left", true, false, EditorAction.PreviousSection, MoveGroup, "Go to the previous section marker", Alt: true),
        new("Right", true, false, EditorAction.NextSection, MoveGroup, "Go to the next section marker", Alt: true),
        new("Left", false, true, EditorAction.ExtendLeft, SelectGroup, "Select more to the left"),
        new("Right", false, true, EditorAction.ExtendRight, SelectGroup, "Select more to the right"),
        new("A", true, false, EditorAction.SelectAll, SelectGroup, "Select the whole song"),
        new("Escape", false, false, EditorAction.ClearSelection, SelectGroup, "Clear the selection and close the hint"),
        new("F7", false, false, EditorAction.SelectionMode, SelectGroup, "Selection mode: New, Add or Subtract"),
        new("Z", true, false, EditorAction.Undo, EditGroup, "Undo"),
        new("Y", true, false, EditorAction.Redo, EditGroup, "Redo"),
        new("Z", true, true, EditorAction.Redo, EditGroup, "Redo, as Ctrl+Y does"),
        new("C", true, false, EditorAction.Copy, EditGroup, "Copy"),
        new("X", true, false, EditorAction.Cut, EditGroup, "Cut"),
        new("V", true, false, EditorAction.Paste, EditGroup, "Paste"),
        new("Delete", false, false, EditorAction.Delete, EditGroup, "Delete the note or the selection"),
        new("O", true, false, EditorAction.OpenSong, FileGroup, "Open a song"),
        new("S", true, false, EditorAction.Save, FileGroup, "Save the song"),
        new("N", true, false, EditorAction.NewSong, FileGroup, "New song"),
        new("S", true, true, EditorAction.SaveAs, FileGroup, "Save as a new file"),
        new("C", true, true, EditorAction.SaveCopy, FileGroup, "Save a copy"),
        new("F2", false, false, EditorAction.RenameSong, FileGroup, "Rename the open song, or the song picked in the files panel"),
        new("Delete", true, true, EditorAction.DeleteSong, FileGroup, "Delete the open song (asks first)"),
        new("E", true, true, EditorAction.ShowInFolder, FileGroup, "Show the song in its folder"),
        new("P", true, false, EditorAction.Print, FileGroup, "Print the song"),
        new("W", true, false, EditorAction.CloseSong, FileGroup, "Close the song"),
        new("B", true, false, EditorAction.SelectBar, BarGroup, "Select the bar"),
        new("Insert", true, false, EditorAction.InsertBar, BarGroup, "Insert a bar before this one"),
        new("Insert", false, false, EditorAction.InsertBarAfter, BarGroup, "Insert bars after this one (asks how many)", Alt: true),
        new("Insert", true, true, EditorAction.AddTrack, TrackGroup, "Add a track"),
        new("Delete", true, false, EditorAction.DeleteBar, BarGroup, "Delete the bar or the selected bars"),
        new("Delete", false, true, EditorAction.ClearBar, BarGroup, "Clear the bar: one whole-bar rest"),
        new("E", true, false, EditorAction.Ending, BarGroup, "Ending of the bar (1. to 8.)"),
        new("T", true, false, EditorAction.TimeSignature, BarGroup, "Time signature of the bar"),
        new("K", true, false, EditorAction.KeySignature, BarGroup, "Key of the bar"),
        new("R", true, false, EditorAction.Repeat, BarGroup, "Repeat of the bar"),
        new("9", true, false, EditorAction.SpellSharp, NotesGroup, "Write the note with a sharp"),
        new("7", true, false, EditorAction.SpellFlat, NotesGroup, "Write the note with a flat"),
        new("8", true, false, EditorAction.SpellNatural, NotesGroup, "Write the note with a natural"),
        new("A", true, true, EditorAction.SpellAutomatic, NotesGroup, "Write the note as the key says"),
        new("+", true, false, EditorAction.ZoomIn, ViewGroup, "Zoom in"),
        new("-", true, false, EditorAction.ZoomOut, ViewGroup, "Zoom out"),
        new("L", true, false, EditorAction.ToggleLayout, ViewGroup, "Page view or line view"),
        new("F", true, true, EditorAction.ToggleFiles, ViewGroup, "Show or hide the files panel"),
        new("D", true, true, EditorAction.ToggleDetails, ViewGroup, "Show or hide the details panel"),
        // Guitar Pro's F11 is Full Screen, but F11 is Count-in here; Alt+Enter is the key Windows programs use for it.
        new("Enter", false, false, EditorAction.ToggleFullScreen, ViewGroup, "Full screen on or off", Alt: true),
        new("J", true, false, EditorAction.Follow, PlayGroup, "Follow the play line again"),
        new("Space", false, false, EditorAction.PlayPause, PlayGroup, "Play from the cursor, or pause"),
        new("Space", false, true, EditorAction.StopPlay, PlayGroup, "Stop playing"),
        new("Space", true, false, EditorAction.PlaySelection, PlayGroup, "Play the selection"),
        new("F9", false, false, EditorAction.ToggleLoop, PlayGroup, "Loop on or off"),
        new("F12", false, false, EditorAction.ToggleMetronome, PlayGroup, "Metronome on or off"),
        new("F11", false, false, EditorAction.ToggleCountIn, PlayGroup, "Count-in on or off"),
        new("PageDown", true, true, EditorAction.SlowerPlay, PlayGroup, "Play slower: the next lower speed of the speed list"),
        new("PageUp", true, true, EditorAction.FasterPlay, PlayGroup, "Play faster: the next higher speed of the speed list"),
        new(NoKey + EditorAction.LoopBars, false, false, EditorAction.LoopBars, PlayGroup, "Loop the selected bars, or the cursor's bar (F9 then plays the loop)"),
        new(NoKey + EditorAction.ClearBarLoop, false, false, EditorAction.ClearBarLoop, PlayGroup, "Take the loop away"),
        new(NoKey + EditorAction.SpeedTrainer, false, false, EditorAction.SpeedTrainer, PlayGroup, "Loop that gets 5% faster each pass, up to a top speed"),
        new("PageUp", true, false, EditorAction.PreviousBar, PlayGroup, "Previous bar"),
        new("PageDown", true, false, EditorAction.NextBar, PlayGroup, "Next bar"),
        new("F8", false, false, EditorAction.NextToCheck, CheckGroup, "Next unsure note"),
        new("F8", false, true, EditorAction.PreviousToCheck, CheckGroup, "Previous unsure note"),
        new("F4", true, false, EditorAction.KeepUnsure, CheckGroup, "Keep note"),
        new("F4", false, false, EditorAction.CheckBarLengths, CheckGroup, "Check bar lengths: mark the bars that do not fill their time signature with a + or a - and list them, or switch the marks off"),
        new(NoKey + EditorAction.CheckSong, false, false, EditorAction.CheckSong, CheckGroup, "Song check: list bar lengths, tuplets, hammer-ons, high frets, overlapping notes and notes out of range"),
        new("F9", false, true, EditorAction.DeleteUnsure, CheckGroup, "Delete note"),
        new("F9", true, false, EditorAction.AcceptAllUnsure, CheckGroup, "Accept all unsure notes"),
        new("Apps", false, false, EditorAction.ContextMenu, EditGroup, "Menu of the selected item"),
        new("F10", false, true, EditorAction.ContextMenu, EditGroup, "Menu of the selected item"),
        new("F6", true, false, EditorAction.ToggleFretboard, ViewGroup, "Show or hide the fretboard and keyboard"),
        new("0", true, false, EditorAction.TogglePercussion, ViewGroup, "Show or hide the percussion pane"),
        new("B", true, true, EditorAction.ToggleMixer, ViewGroup, "Show or hide the volume and pan sliders in the track strip"),
        new("F3", false, false, EditorAction.SwitchPianoRoll, ViewGroup, "Switch between the score and the piano roll"),
        new(NoKey, false, false, EditorAction.SplitPianoRoll, ViewGroup, "Piano roll under the score (split view)"),
        new("Q", true, false, EditorAction.FindTool, EditorTools.KeyGroup, "Find a tool or a menu line by its name"),
        new("L", true, true, EditorAction.SelectAlternating, EditorTools.KeyGroup, "Select with offset: select every Nth beat (opens set to Every Nth, Offset 0)"),
        new("V", false, false, EditorAction.RollPencil, RollGroup, "Pencil tool", EditorKeyScope.Roll),
        new("E", false, false, EditorAction.RollSelect, RollGroup, "Select tool", EditorKeyScope.Roll),
        new("S", false, false, EditorAction.RollStamp, RollGroup, "Stamp tool: click to place a whole chord", EditorKeyScope.Roll),
        new("Enter", false, false, EditorAction.RollStampPlace, RollGroup, "Stamp tool: place the chord at the mouse (Esc cancels); any other tool: select the note at the cursor", EditorKeyScope.Roll),
        new("X", false, false, EditorAction.RollErase, RollGroup, "Erase tool while the key is held; the tool you had comes back when you let go", EditorKeyScope.Roll),
        new("C", false, false, EditorAction.RollCut, RollGroup, "Cut tool: click a note to split it, drag across notes to slice them (Ctrl on release deletes the part after the cut, Shift the part before)", EditorKeyScope.Roll),
        new("B", false, false, EditorAction.RollBrush, RollGroup, "Brush tool: drag across rows to paint notes of the grid step", EditorKeyScope.Roll),
        new("P", false, false, EditorAction.RollPoint, RollGroup, "Point tool: drag a point of a note's pitch curve (Shift snaps to semitones); double-click or Alt+click a note to add a point; right-click or double-click a point to delete it", EditorKeyScope.Roll),
        new("Z", false, false, EditorAction.RollZoomFit, RollGroup, "Zoom to fit: the selected notes, else all the notes of the voice you edit", EditorKeyScope.Roll),
        new("Up", false, false, EditorAction.RollUp, RollGroup, "Selected notes a semitone higher (Ctrl+Up: an octave); with none selected, the cursor up", EditorKeyScope.Roll),
        new("Down", false, false, EditorAction.RollDown, RollGroup, "Selected notes a semitone lower (Ctrl+Down: an octave); with none selected, the cursor down", EditorKeyScope.Roll),
        new("Left", false, false, EditorAction.RollLeft, RollGroup, "Selected notes one grid step earlier; with none selected, the cursor one beat back", EditorKeyScope.Roll),
        new("Right", false, false, EditorAction.RollRight, RollGroup, "Selected notes one grid step later; with none selected, the cursor one beat on", EditorKeyScope.Roll),
        new("Left", false, true, EditorAction.RollBeatLeft, RollGroup, "Selected notes one beat earlier; with none selected, scroll one bar back", EditorKeyScope.Roll),
        new("Right", false, true, EditorAction.RollBeatRight, RollGroup, "Selected notes one beat later; with none selected, scroll one bar on", EditorKeyScope.Roll),
        new("PageUp", false, false, EditorAction.RollScrollBack, RollGroup, "Scroll back by the width the roll shows", EditorKeyScope.Roll),
        new("PageDown", false, false, EditorAction.RollScrollOn, RollGroup, "Scroll on by the width the roll shows", EditorKeyScope.Roll),
        new("Delete", false, false, EditorAction.RollDelete, RollGroup, "Delete the selected notes", EditorKeyScope.Roll),
        new("Escape", false, false, EditorAction.RollCancel, RollGroup, "Cancel the drag, else clear the selection", EditorKeyScope.Roll),
        new("Insert", false, false, EditorAction.RollInsertNote, RollGroup, "Add a note of the current length at the cursor (on a tab: the open string)", EditorKeyScope.Roll),
        new("Q", false, false, EditorAction.RollQuantize, RollGroup, "Quantize the selected notes with the Quantize settings", EditorKeyScope.Roll),
        new("Q", false, true, EditorAction.RollQuantizeSettings, RollGroup, "Quantize settings: open the Quantize tool with its settings", EditorKeyScope.Roll),
        new("G", false, false, EditorAction.RollStrum, RollGroup, "Strum the selected chords with the Strum settings", EditorKeyScope.Roll),
        new("G", false, true, EditorAction.RollStrumSettings, RollGroup, "Strum settings: open the Chord to strum tool with its settings", EditorKeyScope.Roll),
        new("-", false, false, EditorAction.RollOctaveDown, RollGroup, "Keyboard piano: play an octave lower (Minus; the number pad minus too)", EditorKeyScope.Roll),
        new("=", false, false, EditorAction.RollOctaveUp, RollGroup, "Keyboard piano: play an octave higher (Equals; the number pad plus too)", EditorKeyScope.Roll),
    ];

    /// <summary>
    /// The keys that are not taken while a song is being read and the old one is covered: close the window, its menu, and the keys that work everywhere in
    /// ScoreShaper. Alt alone, F10 and the menu letters would put the keyboard into the menu bar under the cover.
    /// </summary>
    public static bool PassesWhileOpening(string keyName, bool ctrl, bool shift, bool alt)
    {
        if (alt)
        {
            return !ctrl && !shift && keyName is "F4" or "Space";
        }

        // Windows gives the "/" key two names.
        string name = keyName == "Oem2" ? "OemQuestion" : keyName;
        return !shift && AppKeys.All.Append(AppKeys.ShortcutsSecondKey)
            .Any(key => key.Group == AppKeys.EverywhereGroup && key.KeyName == name && key.Ctrl == ctrl);
    }

    /// <summary>Every default key of the Editor: the rows above, then the keys of the registered score tools (<see cref="EditorTools"/>). The person's own keys are not in it.</summary>
    public static readonly IReadOnlyList<EditorKey> Defaults = With(EditorTools.Registry);

    private static volatile IReadOnlyList<EditorKey> current = Defaults;

    /// <summary>Every key of the Editor as it works now: <see cref="Defaults"/> with the person's own keys over them (<see cref="UseOverrides"/>). Lookups, menus, tooltips and the shortcut list read this.</summary>
    public static IReadOnlyList<EditorKey> All => current;

    /// <summary>The person's own keys changed: texts that show a key are read again.</summary>
    public static event EventHandler? KeysChanged;

    /// <summary>Makes the person's own keys (action name to key words, as saved in the settings) the live keys; empty goes back to the defaults. Unknown names and keys that clash are left out.</summary>
    public static void UseOverrides(IReadOnlyDictionary<string, string> overrides)
    {
        current = EditorKeyOverrides.Apply(Defaults, overrides);
        KeysChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>The rows above and the key rows of these tools.</summary>
    public static IReadOnlyList<EditorKey> With(ToolRegistry tools) => [.. BaseRows, .. tools.KeyRows];

    /// <summary>The key's own name: digits, minus, plus and dot are the same key on the main keys and the number pad. WPF's Key has two names for the page keys (same value), and ToString gives either.</summary>
    public static string Normalize(string keyName) => keyName switch
    {
        "Prior" => "PageUp",
        "Next" => "PageDown",
        "Return" => "Enter",
        "OemMinus" or "Subtract" => "-",
        "OemPlus" or "Add" => "+",
        "OemPeriod" or "Decimal" => ".",
        _ when keyName.Length == 2 && keyName[0] == 'D' && char.IsDigit(keyName[1]) => keyName[1].ToString(),
        _ when keyName.Length == 7 && keyName.StartsWith("NumPad", StringComparison.Ordinal) && char.IsDigit(keyName[6]) => keyName[6].ToString(),
        _ => keyName,
    };

    // Play and stop, the on and off keys, what writes or changes one thing per press, and the roll's keys that run a tool.
    private static readonly HashSet<EditorAction> OncePerPress =
    [
        EditorAction.PlayPause, EditorAction.StopPlay, EditorAction.PlaySelection, EditorAction.ToggleLoop, EditorAction.ToggleMetronome, EditorAction.ToggleCountIn,
        EditorAction.SwitchPianoRoll, EditorAction.SplitPianoRoll, EditorAction.ToggleLayout, EditorAction.ToggleFiles, EditorAction.ToggleDetails,
        EditorAction.ToggleFullScreen, EditorAction.ToggleFretboard, EditorAction.TogglePercussion, EditorAction.ToggleMixer, EditorAction.Follow,
        EditorAction.Fret, EditorAction.Letter, EditorAction.EnterNote, EditorAction.Dot, EditorAction.DoubleDot, EditorAction.Triplet, EditorAction.Quintuplet,
        EditorAction.Sextuplet, EditorAction.Septuplet, EditorAction.Tie, EditorAction.SplitNote, EditorAction.JoinNotes, EditorAction.InsertMode,
        EditorAction.SwitchStaff, EditorAction.SelectionMode, EditorAction.CheckBarLengths, EditorAction.Ending, EditorAction.InsertBar,
        EditorAction.InsertBarAfter, EditorAction.DeleteBar, EditorAction.KeepUnsure, EditorAction.DeleteUnsure, EditorAction.ShowInFolder,
        EditorAction.OpenSong, EditorAction.Save, EditorAction.TapTempo, EditorAction.JoinRollNotes, EditorAction.ChopNotes, EditorAction.RampNote,
        EditorAction.VibratoQuick, EditorAction.RollQuantize, EditorAction.RollQuantizeSettings, EditorAction.RollStrum, EditorAction.RollStrumSettings,
        EditorAction.ToggleCurvePoints,
    ];

    /// <summary>True for an action that runs once however long its key is held; every other one repeats with the key (arrows, Undo, Delete, the length keys).</summary>
    public static bool ActsOncePerPress(EditorAction action) => OncePerPress.Contains(action);

    /// <summary>The row of the scope for a pressed key, or null when the key does nothing here. Ctrl must match; Shift must match for named keys (arrows, Home) and is free for characters (a plus is Shift and the equals key).</summary>
    public static EditorKey? Find(string keyName, bool ctrl, bool shift, EditorKeyScope scope = EditorKeyScope.Editor, bool alt = false) =>
        Find(All, keyName, ctrl, shift, scope, alt);

    /// <summary>The row as it works now for a default row (a registered tool's key): the person's own key for it, or the row itself when it is not one of the <see cref="Defaults"/> (a test's own tool).</summary>
    public static EditorKey Live(EditorKey defaultRow)
    {
        for (int index = 0; index < Defaults.Count; index++)
        {
            if (ReferenceEquals(Defaults[index], defaultRow))
            {
                return All[index];
            }
        }

        return defaultRow;
    }

    /// <summary>
    /// The A-G row: a letter writes that note, but only on a track that cannot have tab (<see cref="EditorScreen.LettersWriteNotes"/>, a piano). It is not in <see cref="All"/>, so the person
    /// cannot rebind it and it never clashes with a plain letter key (B is Guitar bend on a guitar); <see cref="FindInScore"/> and the shortcuts window add it.
    /// </summary>
    public static readonly EditorKey NoteLetterRow = new("A-G", false, false, EditorAction.Letter, NotesGroup, "Note on the staff, as the staff shows it, on a track without strings such as piano");

    /// <summary>
    /// <see cref="Find"/> for a key pressed in the score. On a track where letters write notes (<paramref name="lettersWriteNotes"/>) A to G with no Ctrl and no Alt (Shift is free) give
    /// <see cref="NoteLetterRow"/> before any other row; everywhere else this is Find.
    /// </summary>
    public static EditorKey? FindInScore(string keyName, bool ctrl, bool shift, bool alt, bool lettersWriteNotes)
    {
        string key = Normalize(keyName);
        bool isNoteLetter = lettersWriteNotes && !ctrl && !alt && key.Length == 1 && key[0] is >= 'A' and <= 'G';
        return isNoteLetter ? NoteLetterRow : Find(keyName, ctrl, shift, alt: alt);
    }

    /// <summary>The same lookup in the given rows (the defaults, or the defaults with the person's own keys).</summary>
    public static EditorKey? Find(IReadOnlyList<EditorKey> allRows, string keyName, bool ctrl, bool shift, EditorKeyScope scope = EditorKeyScope.Editor, bool alt = false)
    {
        string key = Normalize(keyName);
        var rows = allRows.Where(row => row.Scope == scope && row.Alt == alt).ToList();
        var exact = rows.FirstOrDefault(row => row.Ctrl == ctrl && Contains(row, key) && row.Shift == shift);
        return exact ?? (key.Length == 1 ? rows.FirstOrDefault(row => row.Ctrl == ctrl && Contains(row, key) && !row.Shift) : null);
    }

    /// <summary>
    /// Open a song or Save, when the pressed key is the one the given rows have for it; else null. In a box, a drop-down list or the files panel
    /// (<paramref name="isInBox"/>) only a key with Ctrl or Alt or a function key counts: a plain own key such as W is typed there.
    /// </summary>
    public static EditorAction? FileActionOf(IReadOnlyList<EditorKey> rows, string keyName, bool ctrl, bool shift, bool alt, bool isInBox)
    {
        var action = Find(rows, keyName, ctrl, shift, alt: alt)?.Action;
        if (action is not (EditorAction.OpenSong or EditorAction.Save))
        {
            return null;
        }

        bool isFunctionKey = keyName.Length > 1 && keyName[0] == 'F' && char.IsDigit(keyName[1]);
        return !isInBox || ctrl || alt || isFunctionKey ? action : null;
    }

    /// <summary>The Editor window runs this action itself (it is not a move or an edit of the music): the key works from any part of the Editor. A tool with a key of the roll's scope is run by the roll.</summary>
    public static bool IsRunByWindow(EditorAction action) =>
        RunByWindow.Contains(action) || EditorTools.Registry.ForAction(action) is { Key.Scope: EditorKeyScope.Editor };

    /// <summary>
    /// A menu line of the menu bar runs this action as its menu line (the Editor's <see cref="EditorMenu"/> entry) instead of pressing its key: the window's
    /// own actions and every registered tool. A tool whose key is of the roll's scope is one of them too: its line has no key the score could press, so
    /// pressing the key would do nothing (Tapping, Flam, Rim shot).
    /// </summary>
    public static bool IsRunAsMenuLine(EditorAction action) => IsRunByWindow(action) || EditorTools.Registry.ForAction(action) is not null;

    /// <summary>The words that end the tooltip of a length button: the keys that make a note shorter or longer.</summary>
    public static string LengthKeys() => $"{ShortcutOf(EditorAction.ShorterNote)} shorter, {ShortcutOf(EditorAction.LongerNote)} longer";

    /// <summary>The key as a person says it: "Page Up", "Menu key", and Plus and Minus beside Ctrl or Shift (so the tooltip never reads "Ctrl++").</summary>
    public static string DisplayName(string keyName, bool hasModifier) => keyName switch
    {
        "PageUp" => "Page Up",
        "PageDown" => "Page Down",
        "Apps" => "Menu key",
        "Back" => "Backspace",
        "Escape" => "Esc",
        "+" when hasModifier => "Plus",
        "-" when hasModifier => "Minus",
        _ => Settings.KeyCharacters.NameOf(keyName),
    };

    /// <summary>The key words of an action for a tooltip or menu item ("Ctrl+Z", "0-9"); "" when the action has no row or its row has no key.</summary>
    public static string ShortcutOf(EditorAction action) => All.Where(row => row.Action == action).Select(Shortcut).FirstOrDefault() ?? "";

    /// <summary>The key words of choosing one voice ("Ctrl+Alt+2"): the voice row of the key list stands for 1 to 4 ("1-4").</summary>
    public static string VoiceShortcut(int voice) => ShortcutOf(EditorAction.ActiveVoice).Replace("1-4", voice.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>A tooltip that ends with the key in brackets: "Save the song (Ctrl+S)".</summary>
    public static string WithKey(string words, EditorAction action) => ShortcutOf(action) is { Length: > 0 } shortcut ? $"{words} ({shortcut})" : words;

    /// <summary>The text of the shortcuts window: each group with a line per key.</summary>
    public static string HelpText() => string.Join("\n\n", All.Where(HasKey).GroupBy(row => row.Group)
        .Select(group => group.Key + "\n" + string.Join("\n", group.Select(row => $"{Shortcut(row)}  {LineWords(row)}"))));

    /// <summary>What a key's line says: the words, and for a registered tool its menu name first ("Quantize: move the notes onto a grid"), so a search for the name finds the key.</summary>
    public static string LineWords(EditorKey row) =>
        EditorTools.Registry.ForAction(row.Action) is { } tool && row.Words.Length > 0
            ? $"{tool.Label}: {char.ToLowerInvariant(row.Words[0])}{row.Words[1..]}"
            : row.Words;

    /// <summary>Every single key a row stands for (a range gives each of its keys).</summary>
    public static IEnumerable<string> KeysOf(EditorKey row)
    {
        bool isRange = row.Keys.Length == 3 && row.Keys[1] == '-';
        return isRange ? Enumerable.Range(row.Keys[0], row.Keys[2] - row.Keys[0] + 1).Select(code => ((char)code).ToString()) : [row.Keys];
    }

    // The equals key and the number pad plus both normalize to "+", so a row written as "=" (what the key is called without Shift) answers to them.
    internal static bool Contains(EditorKey row, string key) => KeysOf(row).Contains(key) || (key == "+" && row.Keys == "=");

    /// <summary>The key words of one row ("Ctrl+Z", "0-9").</summary>
    public static string ShortcutOf(EditorKey row) => Shortcut(row);

    /// <summary>Whether the loop band that was clicked is still the chosen thing when this action comes: only Esc, which takes the loop away.</summary>
    public static bool KeepsLoopBandFocus(EditorAction action) => action == EditorAction.ClearSelection;

    /// <summary>False for a row of an action without a key: it is run from its menu line or button, and no list of keys shows it.</summary>
    public static bool HasKey(EditorKey row) => !row.Keys.StartsWith(NoKey, StringComparison.Ordinal);

    private static string Shortcut(EditorKey row) => !HasKey(row) ? "" : (row.Ctrl ? "Ctrl+" : "") + (row.Alt ? "Alt+" : "") + (row.Shift ? "Shift+" : "") + DisplayName(row.Keys, row.Ctrl || row.Alt || row.Shift);
}
