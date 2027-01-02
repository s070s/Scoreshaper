using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing;

/// <summary>A setting that a menu line switches on or off, or a window it opens.</summary>
public enum MenuSetting
{
    None,
    PlayLineAsBar,
    HearEnteredNotes,
    MuteHiddenTracks,

    /// <summary>The song plays with its repeats and jumps as written (on by default); off, it plays straight through.</summary>
    PlayRepeats,
    FitWidth,

    /// <summary>The cursor's track is silent when playing (for this session).</summary>
    MuteTrack,

    /// <summary>Playing goes round (the selection, or the whole song).</summary>
    PlayLoops,

    /// <summary>The metronome clicks while playing.</summary>
    Metronome,

    /// <summary>A bar of clicks before the music.</summary>
    CountIn,

    /// <summary>Only soloed tracks sound when playing (for this session).</summary>
    SoloTrack,

    /// <summary>The music area shows the piano roll instead of the score.</summary>
    PianoRoll,

    /// <summary>The music area shows the piano roll under the score.</summary>
    PianoRollSplit,

    /// <summary>The piano roll shows its velocity lane under the notes.</summary>
    VelocityLane,

    /// <summary>New and moved notes of the piano roll land on the grid lines.</summary>
    RollSnap,

    /// <summary>New and moved notes of the piano roll land on the lit scale.</summary>
    RollScaleLock,

    /// <summary>The piano roll numbers the rows of the lit scale.</summary>
    RollDegrees,

    /// <summary>The Stamp of the piano roll plays each chord it places.</summary>
    RollStampPreview,

    // The next lines only show a tick for what their key does (choosing one runs the key's action, see IsTickOnly).
    InsertMode,
    FilesPanel,
    DetailsPanel,

    /// <summary>The window covers the whole screen without its frame (View menu, Alt+Enter); for this session only, never saved.</summary>
    FullScreen,
    Fretboard,
    Percussion,
    Mixer,
    PageLayout,

    /// <summary>Voices 2 to 4 are drawn in their own colours in the score and the piano roll.</summary>
    ColourVoices,

    /// <summary>Only the active voice is drawn in full and can be clicked; the other voices are faded (the screen only).</summary>
    EditOneVoice,

    /// <summary>The whole-bar rests of voices 2 to 4 are not drawn (the screen only; the rests stay in the song).</summary>
    HideEmptyRests,

    /// <summary>Two or more empty bars are drawn as one number over a thick bar; the bars under the cursor open (the screen only; nothing in the song changes).</summary>
    MultiBarRests,

    /// <summary>Every staff is drawn at the sounding pitch instead of its track's written pitch, on screen and in print (the notes and written pitches in the song never change).</summary>
    ConcertPitch,

    /// <summary>The song shows its dynamics and hairpins on the sheet and in print (the song's own display rule, so it is saved with the song).</summary>
    ShowDynamics,

    /// <summary>The line opens the Parts window (it only has a line in the File menu, no key).</summary>
    PartsWindow,

    /// <summary>The line opens the Export window (File menu; no key). It works like Save: off in the Demo.</summary>
    ExportWindow,

    /// <summary>The line writes the track under the cursor as a text tab file (File menu; no key). Off in the Demo and on a track without strings.</summary>
    TextTabExport,

    /// <summary>The line puts the track under the cursor on the clipboard as a text tab (File menu; no key). Off in the Demo and on a track without strings.</summary>
    TextTabCopy,

    /// <summary>The line writes the whole song as a MusicXML file (File menu; no key). Off in the Demo.</summary>
    MusicXmlExport,

    /// <summary>The line renders the song to a WAV file (File menu; no key): the whole song or the selected bars, or a file for each track. Off in the Demo.</summary>
    AudioExport,

    /// <summary>The line keeps the tracks of the song (no music) as a template of New song's Start from list (File menu; no key). It works like Save: off in the Demo.</summary>
    SaveTemplate,

    /// <summary>The View menu's Part line: a list of the song's parts (and All tracks) that shows one at a time, filled in when the menu opens.</summary>
    PartChoice,

    /// <summary>Played keys of a MIDI keyboard enter notes at the cursor (Note menu; no key). The one switch of the piano roll's Keyboard entry, remembered.</summary>
    MidiKeyboard,

    /// <summary>The Play menu's Record: plays from the cursor and records what is played on a MIDI keyboard into the active track (no key); ticked while a take runs.</summary>
    Record,

    /// <summary>The Note menu's Write last take: writes the last take that could not be written, where a new take would go now.</summary>
    WriteLastTake,

    /// <summary>The Play menu's Add audio file…: a recording that plays along with the song (no key). Works with a song open, also in the Demo.</summary>
    BackingAudio,

    /// <summary>A track with nothing to play on a line leaves that line (the Editor's own setting, also in the Tracks box).</summary>
    HideEmptyStaves,

    // The lists of the More menu that the Play menu has too: each of their lines is one choice (MenuBarItem.Choice).
    LineDelay,
    MetronomeVolume,
    MetronomeSound,
    CountInLength,
}

/// <summary>
/// One line of the menu bar: its words, and what it does. It runs a key action (<paramref name="Action"/>), a line of the track menu
/// (<paramref name="TrackLine"/>, the label EditorMenu gives it) or switches a setting. A line with no words is a separator.
/// <paramref name="TakesKeyboard"/>: the line puts the keyboard in a box (a side-panel field, the Go to box), so the music must not take it back.
/// A line with <paramref name="Children"/> opens a submenu of those lines and does nothing itself. A line with a <paramref name="Voice"/> (1 to 4) is a Voice menu choice of the voice
/// typing goes to: it shows a tick when that voice is the active one, and its key is Ctrl+Alt with that number.
/// </summary>
public sealed record MenuBarItem(
    string Label,
    EditorAction? Action = null,
    string TrackLine = "",
    MenuSetting Setting = MenuSetting.None,
    bool TakesKeyboard = false,
    IReadOnlyList<MenuBarItem>? Children = null,
    AppKeyAction? App = null,
    int Voice = 0,
    int? Choice = null,
    string ListName = "")
{
    public bool IsSeparator => Label.Length == 0;

    /// <summary>Whether the line opens a submenu.</summary>
    public bool IsGroup => Children is { Count: > 0 };

    /// <summary>The key words shown at the right of the line ("Ctrl+Z"), taken from the key list; "" for a line without a key.</summary>
    public string KeyText => Action is { } action ? EditorKeys.ShortcutOf(action) : App is { } app ? AppKeys.CaptionOf(app) : Voice > 0 ? EditorKeys.VoiceShortcut(Voice) : "";
}

/// <summary>One menu of the bar: its title and its lines.</summary>
public sealed record MenuBarMenu(string Title, IReadOnlyList<MenuBarItem> Items)
{
    /// <summary>Every line that does something, the lines of its submenus included (no separators, no submenu titles).</summary>
    public IEnumerable<MenuBarItem> Lines => Items.SelectMany(LinesOf).Where(item => !item.IsSeparator);

    private static IEnumerable<MenuBarItem> LinesOf(MenuBarItem item) => item.IsGroup ? item.Children!.SelectMany(LinesOf) : [item];

    // Alt and this letter open the menu. Track takes R, so T stays with Tools (used far more).
    private static readonly Dictionary<string, char> AccessLetters = new()
    {
        ["File"] = 'F',
        ["Edit"] = 'E',
        ["Note"] = 'N',
        ["Bar"] = 'B',
        [EditorMenuBar.VoiceMenuTitle] = 'O',
        ["Track"] = 'R',
        ["View"] = 'V',
        ["Play"] = 'P',
        ["Check"] = 'C',
        [EditorMenuBar.ToolsMenuTitle] = 'T',
    };

    /// <summary>The letter that opens the menu with Alt, or none.</summary>
    public char? AccessLetter => AccessLetters.TryGetValue(Title, out char letter) ? letter : null;

}

/// <summary>What decides which lines of the menu bar are on: the same facts the keys and the toolbar buttons use. HasSelection is for the score tools.</summary>
public sealed record EditorMenuState(
    bool HasSong,
    bool CanSave,
    bool HasOpenFile,
    bool CanChangeOpenFile,
    bool CanUndo,
    bool CanRedo,
    bool HasReview,
    bool HasUnsureNote,
    bool IsStringedTrack,
    bool HasSelection = false,
    ToolNeeds? LastToolNeeds = null,
    bool HasLaneValues = false,
    bool IsPageLayout = true,
    bool IsDrumTrack = false,
    bool HasItemUnderCursor = false,
    bool IsOnTab = false,
    bool HasRollScale = false);

/// <summary>
/// The menu bar of the Editor (E6): every action of the key list in one of its menus, with its key. It is a fixed list, built once; the
/// window only draws it and asks <see cref="IsEnabled"/> when a menu opens. Typing a fret or a letter (0-9, A-G) and the menu key have no line:
/// they are not commands one chooses from a menu.
/// </summary>
public static class EditorMenuBar
{
    /// <summary>The one sign that ends every line, button and tool name that opens a window (the Windows 11 ellipsis, not three full stops).</summary>
    public const string DialogMark = "…";

    /// <summary>Key rows that have no line in the bar (Ctrl+Shift+L opens the Select with offset line).</summary>
    public static readonly IReadOnlyList<EditorAction> NotInTheBar = [EditorAction.Fret, EditorAction.Letter, EditorAction.EnterNote, EditorAction.ActiveVoice, EditorAction.ContextMenu, EditorAction.RollSlide, EditorAction.SelectAlternating];

    /// <summary>The track menu line that renames the track (the file is renamed by F2, "Rename file…").</summary>
    public const string RenameTrackLine = "Rename track…";
    public const string DuplicateTrackLine = "Duplicate track";
    public const string KitMapLine = "Kit map…";
    public const string SoundLine = "Sound…";
    public const string ResetMixLine = "Reset mixer";

    /// <summary>The Track menu's Colour submenu: the eight roll colours (<see cref="TrackColours.Names"/>) and this line, which takes the colour away.</summary>
    public const string ColourLine = "Colour";
    public const string NoColourLine = "No colour";

    // One name per action, shared by this bar, the More menu and the files panel (EditorView.xaml uses these through x:Static).
    // A line that opens a window or asks first ends in the one-sign ellipsis.
    public const string OpenSongLine = "Open song…";
    public const string SaveAsLine = "Save as…";
    public const string SaveCopyLine = "Save a copy…";
    public const string ExportLine = "Export…";
    public const string ExportTextTabLine = "Export as text tab…";
    public const string CopyTextTabLine = "Copy as text tab";
    public const string ExportMusicXmlLine = "Export as MusicXML…";
    public const string ExportAudioLine = "Export as audio…";
    public const string SaveTemplateLine = "Save as template…";
    public const string PrintLine = "Print…";
    public const string RenameFileLine = "Rename file…";
    public const string SongInformationLine = "Song information…";
    public const string BeatTextLine = "Text…";
    public const string OtherTupletLine = "Other tuplet…";
    public const string SectionLine = "Section…";
    public const string JumpLine = "Jump…";
    public const string TrackClefLine = "Track clef…";
    public const string ChangeClefLine = "Change clef at this bar…";
    public const string PickupBarLine = "Pickup bar…";
    public const string BarlineLine = "Barline…";
    public const string BarNumbersLine = "Bar numbers…";
    public const string BarsPerLineLine = "Bars per line…";
    public const string TrackNamesLine = "Track names…";
    public const string ChordNameLine = "Chord name…";
    public const string NameFromNotesLine = "Name from notes";
    public const string ChordBoxLine = "Chord box…";
    public const string LyricsLine = "Lyrics…";
    public const string DuplicateSectionLine = "Duplicate section";
    public const string AddVoiceLine = "Add voice";
    public const string RemoveVoiceLine = "Remove voice…";
    public const string DeleteEmptyRestsLine = "Delete empty rests";
    public const string MoveToVoiceLine = "Move to voice";
    public const string CopyVoiceLine = "Copy voice to…";
    public const string SplitIntoVoicesLine = "Split into voices";
    public const string MergeVoicesLine = "Merge voices into chords";
    public const string MergeTracksLine = "Merge tracks as voices…";
    public const string SplitIntoTracksLine = "Split into tracks…";
    public const string MoveToTrackLine = "Move to track…";
    public const string MakeSlashesLine = "Make slashes";
    public const string BackToNotesLine = "Back to notes";
    public const string CleanUpLine = "Clean up";
    public const string NewSongLine = "New song…";
    public const string InsertBarAfterLine = "Insert bar after…";
    public const string TuningLine = "Tuning…";
    public const string DeleteTrackLine = "Delete track…";

    /// <summary>The Play menu's line that brings the view back to the play line; the piano roll's menu says the same.</summary>
    public const string FollowLine = "Follow";
    public const string PartsLine = "Parts…";

    /// <summary>The Note menu's switch for step entry from a MIDI keyboard, and the Play menu's line that records a take from it (neither has a key; Guitar Pro 8 has none).</summary>
    public const string MidiKeyboardLine = "MIDI keyboard";
    public const string RecordLine = "Record";

    /// <summary>Two switches of the piano roll; the right-click menu of an empty place has them too.</summary>
    public const string SnapToGridLine = "Snap to grid";
    public const string ScaleLockLine = "Scale lock";
    public const string WriteTakeLine = "Write last take";

    /// <summary>The Play menu's line that adds the audio file a song plays along with (WAV, MP3, FLAC or M4A); the audio's strip and its Audio row in the track strip show while one is added.</summary>
    public const string AddAudioLine = "Add audio file…";

    public const string RenumberMarkersLine = "Renumber markers";
    public const string DeleteSongLine = "Delete song…";
    public const string CloseSongLine = "Close song";

    /// <summary>The three play switches: the same words in the Play menu and in the More menu.</summary>
    public const string PlayLineAsBarLine = "Play line as a bar";
    public const string HearNotesLine = "Hear notes while entering them";
    public const string MuteHiddenTracksLine = "Mute hidden tracks";

    /// <summary>The play switch of the Play menu and the More menu that plays the song with its repeats and jumps (on by default); off, it plays straight through.</summary>
    public const string PlayRepeatsLine = "Play repeats";

    /// <summary>The Play menu and right-click menu lines of the loop of bars and the speed trainer.</summary>
    public const string LoopBarsLine = "Loop these bars";
    public const string ClearLoopLine = "Clear the loop";
    public const string SpeedTrainerLine = "Speed trainer…";

    /// <summary>The Check menu lines of the Song check (the second also lists tuplets, hammer-ons, frets, overlapping notes and notes out of range).</summary>
    public const string CheckBarLengthsLine = "Check bar lengths";
    public const string CheckSongLine = "Check song…";

    /// <summary>The More menu list that draws the play line later, for sound that reaches the ears late.</summary>
    public const string LineDelayMenuLine = "Play line later";

    /// <summary>The line of one choice of the Play line later list: "No delay", "25 ms later", ...</summary>
    public static string LineDelayLabel(int milliseconds) => milliseconds <= 0 ? "No delay" : $"{milliseconds} ms later";

    /// <summary>The More menu list that sets how loud the metronome and the count-in click (the piano roll's Metronome volume tool sets the same value).</summary>
    public const string MetronomeVolumeMenuLine = "Metronome volume";

    /// <summary>The line of one choice of the Metronome volume list: "Off", "25 %", ...</summary>
    public static string MetronomeVolumeLabel(int percent) => percent <= 0 ? "Off" : $"{percent}%";

    /// <summary>The More menu list that sets the sound of the metronome and the count-in clicks: "Click" or "Claves" (<see cref="ClickSounds.Label"/>).</summary>
    public const string MetronomeSoundMenuLine = "Metronome sound";

    /// <summary>The More menu list that sets how many bars the count-in clicks: "1 bar" or "2 bars" (<see cref="ClickSounds.CountInLabel"/>).</summary>
    public const string CountInLengthMenuLine = "Count-in length";

    /// <summary>The title of the menu of the voices: the voice typing goes to and every action that adds, moves, copies, splits or merges voices.</summary>
    public const string VoiceMenuTitle = "Voice";

    /// <summary>The title of the menu of the score tools.</summary>
    public const string ToolsMenuTitle = "Tools";

    private const string NoteMenuTitle = "Note";

    private static readonly string[] StringedTrackLines = [TuningLine, "Capo", "Tab only", "Staff and tab"];

    private const int LineDelayStep = 25;
    public const int MostLineDelay = 300;

    /// <summary>The choices of the four lists of the More menu and the Play menu, as the settings keep them.</summary>
    public static IReadOnlyList<int> LineDelayChoices => [.. Enumerable.Range(0, (MostLineDelay / LineDelayStep) + 1).Select(step => step * LineDelayStep)];

    public static IReadOnlyList<int> MetronomeVolumeChoices => [ClickTrack.SilentVolumePercent, 25, 50, 75, ClickTrack.LoudestVolumePercent];

    public static IReadOnlyList<int> MetronomeSoundChoices => [(int)ClickSound.Click, (int)ClickSound.WoodBlock];

    public static IReadOnlyList<int> CountInBarsChoices => [ClickSounds.OneBar, ClickSounds.TwoBars];

    // A submenu with one line for each choice of a list.
    private static MenuBarItem ChoiceList(string title, MenuSetting setting, IReadOnlyList<int> choices, Func<int, string> labelOf) =>
        new(title, Children: [.. choices.Select(choice => new MenuBarItem(labelOf(choice), Setting: setting, Choice: choice, ListName: title))]);

    private static readonly MenuBarItem Separator = new("");

    /// <summary>The first line of the Tools menu: a box to find a tool by its name (it takes the keyboard).</summary>
    private static readonly MenuBarItem FindToolLine = Line("Find a tool…", EditorAction.FindTool, takesKeyboard: true);

    private static readonly MenuBarMenu[] BaseMenus =
    [
        new("File",
        [
            Line(OpenSongLine, EditorAction.OpenSong),
            Line(NewSongLine, EditorAction.NewSong),
            Line("Save", EditorAction.Save),
            Line(SaveAsLine, EditorAction.SaveAs),
            Line(SaveCopyLine, EditorAction.SaveCopy),
            new(ExportLine, Setting: MenuSetting.ExportWindow),
            new(ExportTextTabLine, Setting: MenuSetting.TextTabExport),
            new(CopyTextTabLine, Setting: MenuSetting.TextTabCopy),
            new(ExportMusicXmlLine, Setting: MenuSetting.MusicXmlExport),
            new(ExportAudioLine, Setting: MenuSetting.AudioExport),
            Line(PrintLine, EditorAction.Print),
            Separator,
            Line(SongInformationLine, EditorAction.SongInformation),
            new(PartsLine, Setting: MenuSetting.PartsWindow),
            new(SaveTemplateLine, Setting: MenuSetting.SaveTemplate),
            Line(RenameFileLine, EditorAction.RenameSong),
            Line(DeleteSongLine, EditorAction.DeleteSong),
            Line("Show in folder", EditorAction.ShowInFolder),
            Separator,
            Line(CloseSongLine, EditorAction.CloseSong),
        ]),
        new("Edit",
        [
            Line("Undo", EditorAction.Undo),
            Line("Redo", EditorAction.Redo),
            Separator,
            Line("Cut", EditorAction.Cut),
            Line("Copy", EditorAction.Copy),
            Line("Paste", EditorAction.Paste),
            Line("Delete", EditorAction.Delete),
            Line("Clear techniques", EditorAction.ClearTechniques),
            Line(SplitIntoTracksLine, EditorAction.SplitIntoTracks),
            Line(MoveToTrackLine, EditorAction.MoveToTrack),
            Separator,
            Line("Select all", EditorAction.SelectAll),
            Line("Select left", EditorAction.ExtendLeft),
            Line("Select right", EditorAction.ExtendRight),
            Line("Selection mode", EditorAction.SelectionMode),
            Line("Clear selection", EditorAction.ClearSelection),
        ]),
        new("Note",
        [
            Line("Rest", EditorAction.Rest),
            Line("Dot", EditorAction.Dot),
            Line("Double dot", EditorAction.DoubleDot),
            Line("Triplet", EditorAction.Triplet),
            Line("Quintuplet", EditorAction.Quintuplet),
            Line("Sextuplet", EditorAction.Sextuplet),
            Line("Septuplet", EditorAction.Septuplet),
            Line(OtherTupletLine, EditorAction.OtherTuplet),
            Line("Tie", EditorAction.Tie),
            Separator,
            Line("Shorter note", EditorAction.ShorterNote),
            Line("Longer note", EditorAction.LongerNote),
            Line("Split note", EditorAction.SplitNote),
            Line("Join notes", EditorAction.JoinNotes),
            Line("Halve lengths", EditorAction.HalveLengths),
            Line("Double lengths", EditorAction.DoubleLengths),
            Line("Insert mode", EditorAction.InsertMode, setting: MenuSetting.InsertMode),
            new(MidiKeyboardLine, Setting: MenuSetting.MidiKeyboard),
            new(WriteTakeLine, Setting: MenuSetting.WriteLastTake),
            Line("Tab or staff", EditorAction.SwitchStaff),
            Line(BeatTextLine, EditorAction.BeatText),
            Line(ChordNameLine, EditorAction.ChordName),
            Line(NameFromNotesLine, EditorAction.NameFromNotes),
            Line(ChordBoxLine, EditorAction.ChordBox),
            Line(LyricsLine, EditorAction.Lyrics),
            Separator,
            Line("Spell sharp", EditorAction.SpellSharp),
            Line("Spell flat", EditorAction.SpellFlat),
            Line("Spell natural", EditorAction.SpellNatural),
            Line("Spell automatic", EditorAction.SpellAutomatic),
        ]),
        new("Bar",
        [
            Line("Select bar", EditorAction.SelectBar),
            Line("Insert bar before", EditorAction.InsertBar),
            Line(InsertBarAfterLine, EditorAction.InsertBarAfter),
            Line("Delete bar", EditorAction.DeleteBar),
            Line("Clear bar", EditorAction.ClearBar),
            Separator,
            Line("Time signature…", EditorAction.TimeSignature, takesKeyboard: true),
            Line("Key signature…", EditorAction.KeySignature, takesKeyboard: true),
            Line("Tempo…", EditorAction.Tempo),
            Line("Repeat…", EditorAction.Repeat, takesKeyboard: true),
            Line("Ending…", EditorAction.Ending),
            Line(JumpLine, EditorAction.Jump),
            Line(SectionLine, EditorAction.Section),
            Line(DuplicateSectionLine, EditorAction.DuplicateSection),
            Line(RenumberMarkersLine, EditorAction.RenumberMarkers),
            Line(TrackClefLine, EditorAction.TrackClef),
            Line(ChangeClefLine, EditorAction.ChangeClef),
            Line(PickupBarLine, EditorAction.PickupBar),
            Line(BarlineLine, EditorAction.Barline),
            Line(MakeSlashesLine, EditorAction.MakeSlashes),
            Line(BackToNotesLine, EditorAction.BackToNotes),
            Line(CleanUpLine, EditorAction.CleanUp),
        ]),
        new(VoiceMenuTitle,
        [
            VoiceChoice(1),
            VoiceChoice(2),
            VoiceChoice(3),
            VoiceChoice(4),
            Separator,
            Line(AddVoiceLine, EditorAction.AddVoice),
            Line(RemoveVoiceLine, EditorAction.RemoveVoice),
            new(MoveToVoiceLine, Children:
            [
                Line("Voice 1", EditorAction.MoveToVoice1),
                Line("Voice 2", EditorAction.MoveToVoice2),
                Line("Voice 3", EditorAction.MoveToVoice3),
                Line("Voice 4", EditorAction.MoveToVoice4),
            ]),
            Line(CopyVoiceLine, EditorAction.CopyVoice),
            Line(SplitIntoVoicesLine, EditorAction.SplitIntoVoices),
            Line(MergeVoicesLine, EditorAction.MergeVoices),
            Line(MergeTracksLine, EditorAction.MergeTracksAsVoices),
            Line(DeleteEmptyRestsLine, EditorAction.DeleteEmptyRests),
        ]),
        new("Track",
        [
            Line("Previous track", EditorAction.PreviousTrack),
            Line("Next track", EditorAction.NextTrack),
            Separator,
            Line("Add track…", EditorAction.AddTrack),
            TrackLineItem(DuplicateTrackLine, DuplicateTrackLine),
            TrackLineItem(ResetMixLine, ResetMixLine),
            new("Mute track", Setting: MenuSetting.MuteTrack),
            new("Solo track", Setting: MenuSetting.SoloTrack),
            Separator,
            TrackLineItem(RenameTrackLine, RenameTrackLine, takesKeyboard: true),
            TrackLineItem(SoundLine, SoundLine),
            TrackLineItem(TuningLine, TuningLine),
            TrackLineItem("Capo", "Capo", takesKeyboard: true),
            TrackLineItem(KitMapLine, KitMapLine),
            Separator,
            TrackLineItem("Staff only", "Staff only"),
            TrackLineItem("Tab only", "Tab only"),
            TrackLineItem("Staff and tab", "Staff and tab"),
            new(ColourLine, Children: [.. TrackColours.Names.Append(NoColourLine).Select(name => TrackLineItem(name, name))]),
            Separator,
            TrackLineItem("Move up", "Move up"),
            TrackLineItem("Move down", "Move down"),
            TrackLineItem(DeleteTrackLine, DeleteTrackLine),
        ]),
        new("View",
        [
            Line("Zoom in", EditorAction.ZoomIn),
            Line("Zoom out", EditorAction.ZoomOut),
            new("Fit width", Setting: MenuSetting.FitWidth),
            Line("Page or line", EditorAction.ToggleLayout, setting: MenuSetting.PageLayout),
            Line("Files panel", EditorAction.ToggleFiles, setting: MenuSetting.FilesPanel),
            Line("Details panel", EditorAction.ToggleDetails, setting: MenuSetting.DetailsPanel),
            Line("Full screen", EditorAction.ToggleFullScreen, setting: MenuSetting.FullScreen),
            new("Colour voices", Setting: MenuSetting.ColourVoices),
            new("Edit one voice", Setting: MenuSetting.EditOneVoice),
            new("Hide empty rests", Setting: MenuSetting.HideEmptyRests),
            new("Hide empty staves", Setting: MenuSetting.HideEmptyStaves),
            new("Multi-bar rests", Setting: MenuSetting.MultiBarRests),
            new("Concert pitch", Setting: MenuSetting.ConcertPitch),
            new("Show dynamics", Setting: MenuSetting.ShowDynamics),
            new("Part", Setting: MenuSetting.PartChoice),
            Line(BarNumbersLine, EditorAction.BarNumbers),
            Line(BarsPerLineLine, EditorAction.BarsPerLine),
            Line(TrackNamesLine, EditorAction.StaffNames),
            Separator,
            Line("Go to", EditorAction.GoToBar, takesKeyboard: true),
            Line("Previous section", EditorAction.PreviousSection),
            Line("Next section", EditorAction.NextSection),
            Line("Previous beat", EditorAction.PreviousBeat),
            Line("Next beat", EditorAction.NextBeat),
            Line("String up", EditorAction.Up),
            Line("String down", EditorAction.Down),
            Line("Cursor an octave up", EditorAction.OctaveUp),
            Line("Cursor an octave down", EditorAction.OctaveDown),
            Line("Start of bar", EditorAction.BarStart),
            Line("End of bar", EditorAction.BarEnd),
            Line("Start of song", EditorAction.SongStart),
            Line("End of song", EditorAction.SongEnd),
            Line("Page up", EditorAction.PageUp),
            Line("Page down", EditorAction.PageDown),
            Line("Fretboard", EditorAction.ToggleFretboard, setting: MenuSetting.Fretboard),
            Line("Percussion", EditorAction.TogglePercussion, setting: MenuSetting.Percussion),
            Line("Mixer", EditorAction.ToggleMixer, setting: MenuSetting.Mixer),
            Line("Piano roll", EditorAction.SwitchPianoRoll, setting: MenuSetting.PianoRoll),
            Line("Split view", EditorAction.SplitPianoRoll, setting: MenuSetting.PianoRollSplit),
            new("Velocity lane", Setting: MenuSetting.VelocityLane),
            new(SnapToGridLine, Setting: MenuSetting.RollSnap),
            new(ScaleLockLine, Setting: MenuSetting.RollScaleLock),
            new("Scale degrees", Setting: MenuSetting.RollDegrees),
            new("Stamp chord preview", Setting: MenuSetting.RollStampPreview),
            Separator,
            new("Keyboard shortcuts", App: AppKeyAction.Shortcuts),
        ]),
        new("Play",
        [
            Line("Play or pause", EditorAction.PlayPause),
            Line("Play selection", EditorAction.PlaySelection),
            Line("Stop", EditorAction.StopPlay),
            new(RecordLine, Setting: MenuSetting.Record),
            new(AddAudioLine, Setting: MenuSetting.BackingAudio),
            Line("Previous bar", EditorAction.PreviousBar),
            Line("Next bar", EditorAction.NextBar),
            Line(FollowLine, EditorAction.Follow),
            Separator,
            new(PlayLineAsBarLine, Setting: MenuSetting.PlayLineAsBar),
            new(HearNotesLine, Setting: MenuSetting.HearEnteredNotes),
            new(MuteHiddenTracksLine, Setting: MenuSetting.MuteHiddenTracks),
            new(PlayRepeatsLine, Setting: MenuSetting.PlayRepeats),
            ChoiceList(LineDelayMenuLine, MenuSetting.LineDelay, LineDelayChoices, LineDelayLabel),
            ChoiceList(MetronomeVolumeMenuLine, MenuSetting.MetronomeVolume, MetronomeVolumeChoices, MetronomeVolumeLabel),
            ChoiceList(MetronomeSoundMenuLine, MenuSetting.MetronomeSound, MetronomeSoundChoices, choice => ClickSounds.Label((ClickSound)choice)),
            ChoiceList(CountInLengthMenuLine, MenuSetting.CountInLength, CountInBarsChoices, ClickSounds.CountInLabel),
            Separator,
            new("Loop", EditorAction.ToggleLoop, Setting: MenuSetting.PlayLoops),
            Line(LoopBarsLine, EditorAction.LoopBars),
            Line(ClearLoopLine, EditorAction.ClearBarLoop),
            Line(SpeedTrainerLine, EditorAction.SpeedTrainer),
            new("Metronome", EditorAction.ToggleMetronome, Setting: MenuSetting.Metronome),
            new("Count-in", EditorAction.ToggleCountIn, Setting: MenuSetting.CountIn),
            Line("Slower", EditorAction.SlowerPlay),
            Line("Faster", EditorAction.FasterPlay),
        ]),
        new("Check",
        [
            Line("Next unsure note", EditorAction.NextToCheck),
            Line("Previous unsure note", EditorAction.PreviousToCheck),
            Line("Keep note", EditorAction.KeepUnsure),
            Line("Delete note", EditorAction.DeleteUnsure),
            Line("Accept all unsure notes", EditorAction.AcceptAllUnsure),
            Separator,
            Line(CheckBarLengthsLine, EditorAction.CheckBarLengths),
            Line(CheckSongLine, EditorAction.CheckSong),
        ]),
    ];

    /// <summary>The menus of the bar: the fixed ones, then the Tools menu once a score tool is registered (<see cref="EditorTools"/>).</summary>
    public static readonly IReadOnlyList<MenuBarMenu> Menus = WithTools(EditorTools.Registry);

    /// <summary>
    /// The fixed menus and, when the registry holds tools, the Tools menu: a submenu per group of tools (the groups of the right-click menu, in the
    /// order they were registered), so the menu stays short enough for any screen.
    /// </summary>
    public static IReadOnlyList<MenuBarMenu> WithTools(ToolRegistry tools)
    {
        if (tools.All.Count == 0)
        {
            return BaseMenus;
        }

        var menus = BaseMenus.Select(menu => menu.Title == NoteMenuTitle ? WithTechnique(menu, tools) : menu).ToList();

        var groups = tools.ScoreMenuGroups().Select(GroupLine).ToList();
        var rollGroups = tools.RollMenuGroups().Select(GroupLine).ToList();
        if (rollGroups.Count > 0)
        {
            groups.Add(new MenuBarItem(ToolRegistry.PianoRollMenuTitle, Children: rollGroups));
        }

        return [.. menus, new MenuBarMenu(ToolsMenuTitle, [FindToolLine, Separator, .. groups])];
    }

    /// <summary>The Note menu with the Technique submenu (a submenu per technique group) after its lines; unchanged when the registry holds none of its tools.</summary>
    private static MenuBarMenu WithTechnique(MenuBarMenu note, ToolRegistry tools)
    {
        var groups = TechniqueMenu.GroupsIn(tools)
            .Select(found => new MenuBarItem(found.Group.Title, Children: found.Tools.Select(tool => Line(tool.MenuLabel, tool.Action)).ToList()))
            .ToList();
        return groups.Count == 0 ? note : note with { Items = [.. note.Items, Separator, new MenuBarItem(TechniqueMenu.Title, Children: groups)] };
    }

    /// <summary>The setting only shows a tick: choosing its line runs the key action of the line (the switch itself is the key's).</summary>
    public static bool IsTickOnly(MenuSetting setting) =>
        setting is MenuSetting.InsertMode or MenuSetting.FilesPanel or MenuSetting.DetailsPanel or MenuSetting.FullScreen or MenuSetting.Fretboard or MenuSetting.Percussion or MenuSetting.Mixer or MenuSetting.PageLayout;

    /// <summary>The words of the Selection mode line, which says the mode that is on ("Selection mode: Add").</summary>
    public static string SelectionModeLine(SelectionMode mode) => $"Selection mode: {mode}";
    private static MenuBarItem GroupLine(IGrouping<string, EditorTool> group) =>
        new(group.Key, Children: group.Select(tool => Line(tool.MenuLabel, tool.Action)).ToList());

    /// <summary>Whether the line works now. The rules are those of the keys and buttons: no song, no edit; Save and its kin are off in the Demo; Undo and Redo need a step; checking needs a song made from audio.</summary>
    public static bool IsEnabled(MenuBarItem item, EditorMenuState state)
    {
        // The track and view switches need a song; the Play and More switches are preferences and stay on.
        // Fit width works only in the page layout, as the toolbar's Fit button does.
        if (item.Setting == MenuSetting.FitWidth)
        {
            return state.HasSong && state.IsPageLayout;
        }

        if (item.Setting is MenuSetting.RollScaleLock or MenuSetting.RollDegrees)
        {
            return state.HasSong && state.HasRollScale;
        }

        if (item.Setting is MenuSetting.ExportWindow or MenuSetting.MusicXmlExport or MenuSetting.AudioExport or MenuSetting.SaveTemplate)
        {
            return state.HasSong && state.CanSave;
        }

        if (item.Setting is MenuSetting.TextTabExport or MenuSetting.TextTabCopy)
        {
            return state.HasSong && state.CanSave && state.IsStringedTrack;
        }

        if (item.Setting is MenuSetting.MuteTrack or MenuSetting.SoloTrack or MenuSetting.PianoRoll or MenuSetting.PianoRollSplit or MenuSetting.VelocityLane or MenuSetting.RollSnap or MenuSetting.RollStampPreview
            or MenuSetting.InsertMode or MenuSetting.DetailsPanel or MenuSetting.Fretboard or MenuSetting.Percussion or MenuSetting.Mixer or MenuSetting.PageLayout or MenuSetting.ShowDynamics or MenuSetting.PartsWindow or MenuSetting.PartChoice or MenuSetting.Record or MenuSetting.WriteLastTake or MenuSetting.BackingAudio)
        {
            return state.HasSong;
        }

        if (item.Setting != MenuSetting.None || item.App is not null)
        {
            return true;
        }

        if (item.Voice > 0)
        {
            return state.HasSong;
        }

        if (item.IsGroup)
        {
            return item.Children!.Any(child => IsEnabled(child, state));
        }

        if (item.Action is not { } action)
        {
            return state.HasSong && item.TrackLine switch
            {
                KitMapLine => state.IsDrumTrack,
                SoundLine => !state.IsDrumTrack,
                _ => state.IsStringedTrack || !StringedTrackLines.Contains(item.TrackLine),
            };
        }

        if (EditorTools.Registry.ForAction(action) is { } tool)
        {
            return IsToolEnabled(tool, state);
        }

        return action switch
        {
            EditorAction.OpenSong or EditorAction.NewSong or EditorAction.ToggleFiles => true,
            EditorAction.Save or EditorAction.SaveAs or EditorAction.SaveCopy => state.CanSave,
            EditorAction.Print => state.HasSong && state.CanSave,
            EditorAction.RenameSong or EditorAction.DeleteSong => state.CanChangeOpenFile,
            EditorAction.ShowInFolder => state.HasOpenFile,
            EditorAction.Undo => state.CanUndo,
            EditorAction.Redo => state.CanRedo,
            EditorAction.NextToCheck or EditorAction.PreviousToCheck or EditorAction.AcceptAllUnsure => state.HasReview,
            EditorAction.KeepUnsure or EditorAction.DeleteUnsure => state.HasUnsureNote,
            EditorAction.OctaveUp or EditorAction.OctaveDown => state.HasSong && !state.IsDrumTrack && !state.IsOnTab,
            _ => state.HasSong,
        };
    }

    /// <summary>The one rule for a tool's line, here and in Find a tool: what the tool needs, and whether it suits the kind of track.</summary>
    public static bool IsToolEnabled(EditorTool tool, EditorMenuState state) =>
        EditorTools.IsEnabled(tool, state) && TechniqueMenu.IsOnForTrack(tool, state.IsDrumTrack);

    /// <summary>Whether the line shows other words when the mark is there already, so it is named again each time its menu opens.</summary>
    public static bool HasStateWords(MenuBarItem item) =>
        item.Action is { } action && EditorTools.Registry.ForAction(action)?.HasMarkAlready is not null;

    public const string NeedsSongReason = "Open a song first.";
    public const string NeedsSelectionReason = "Select some music first.";

    public const string NothingToUndoReason = "Nothing to undo.";
    public const string NothingToRedoReason = "Nothing to redo.";
    public const string DemoDoesNotSaveReason = "The Demo does not save, export or print.";
    public const string PageLayoutOnlyReason = "Fit width works in the page layout only.";
    public const string NoFileReason = "This song has no saved file to change.";
    public const string NoReviewReason = "This song has no notes to check.";
    public const string NoUnsureNoteReason = "No unsure note is under the cursor.";
    public const string NoRollScaleReason = "Choose a scale in the piano roll first.";
    public const string NoStringsReason = "This track has no strings.";
    public const string DrumTrackOnlyReason = "The kit map belongs to a drum track.";
    public const string NoSoundReason = "A drum track has no sound to change.";
    public const string NotOnDrumTrackReason = "This does not work on a drum track.";
    public const string OnDrumTrackOnlyReason = "This works on a drum track only.";

    /// <summary>Why a line is off now, in one sentence: nothing to use yet (<see cref="DisabledTip"/>), the fact that switches a menu line off (<see cref="LineOffReason"/>), no song open, or no music selected. A group line says the reason its lines share, "" when they differ.</summary>
    public static string OffReason(MenuBarItem item, EditorMenuState state) =>
        item.IsGroup ? SharedOffReason(item, state)
        : DisabledTip(item, state) is { Length: > 0 } tip ? tip
        : LineOffReason(item, state) is { Length: > 0 } reason ? reason
        : state.HasSong ? NeedsSelectionReason : NeedsSongReason;

    private static string SharedOffReason(MenuBarItem group, EditorMenuState state)
    {
        var reasons = group.Children!.Where(child => !child.IsSeparator).Select(child => OffReason(child, state)).Distinct().ToList();
        return reasons.Count == 1 ? reasons[0] : "";
    }

    /// <summary>The reason of a line that is not a tool, with a song open ("Nothing to undo."); "" for a tool line and when no song is open (<see cref="NeedsSongReason"/> says that).</summary>
    private static string LineOffReason(MenuBarItem item, EditorMenuState state)
    {
        if (!state.HasSong)
        {
            return "";
        }

        if (item.Setting == MenuSetting.FitWidth)
        {
            return PageLayoutOnlyReason;
        }

        if (item.Setting is MenuSetting.RollScaleLock or MenuSetting.RollDegrees)
        {
            return state.IsDrumTrack ? NotOnDrumTrackReason : NoRollScaleReason;
        }

        if (item.Setting is MenuSetting.ExportWindow or MenuSetting.MusicXmlExport or MenuSetting.AudioExport or MenuSetting.SaveTemplate)
        {
            return DemoDoesNotSaveReason;
        }

        if (item.Setting is MenuSetting.TextTabExport or MenuSetting.TextTabCopy)
        {
            return state.CanSave ? NoStringsReason : DemoDoesNotSaveReason;
        }

        if (item.Action is not { } action)
        {
            return item.TrackLine switch
            {
                KitMapLine => DrumTrackOnlyReason,
                SoundLine => NoSoundReason,
                { Length: > 0 } => NoStringsReason,
                _ => "",
            };
        }

        if (EditorTools.Registry.ForAction(action) is { } tool && !TechniqueMenu.IsOnForTrack(tool, state.IsDrumTrack))
        {
            return state.IsDrumTrack ? NotOnDrumTrackReason : OnDrumTrackOnlyReason;
        }

        return action switch
        {
            EditorAction.OctaveUp or EditorAction.OctaveDown when state.IsDrumTrack => EditorKeyActions.DrumsHaveNoOctaves,
            EditorAction.OctaveUp or EditorAction.OctaveDown when state.IsOnTab => EditorKeyActions.NoOctaveOnTab,
            EditorAction.Undo => NothingToUndoReason,
            EditorAction.Redo => NothingToRedoReason,
            EditorAction.Save or EditorAction.SaveAs or EditorAction.SaveCopy or EditorAction.Print => DemoDoesNotSaveReason,
            EditorAction.RenameSong or EditorAction.DeleteSong => state.HasOpenFile ? DemoDoesNotSaveReason : NoFileReason,
            EditorAction.ShowInFolder => NoFileReason,
            EditorAction.NextToCheck or EditorAction.PreviousToCheck or EditorAction.AcceptAllUnsure => NoReviewReason,
            EditorAction.KeepUnsure or EditorAction.DeleteUnsure => NoUnsureNoteReason,
            _ => "",
        };
    }

    /// <summary>The tooltip of a line that is off because nothing is there to use yet (no tool run for Repeat last tool, no lane values copied for Paste lane values); "" for every other line.</summary>
    public static string DisabledTip(MenuBarItem item, EditorMenuState state) => item.Action switch
    {
        EditorAction.RepeatLast when state.HasSong && state.LastToolNeeds is null => RepeatLastTool.NoToolYet,
        EditorAction.PasteLaneValues when state.HasSong && !state.HasLaneValues => RollLaneTools.NothingCopied,
        _ => "",
    };

    /// <summary>The words of the menu bar line that runs this action: the right-click menu uses them too, so both say the same.</summary>
    public static string LabelOf(EditorAction action) => Menus.SelectMany(menu => menu.Lines).First(item => item.Action == action).Label;

    private static MenuBarItem Line(string label, EditorAction action, bool takesKeyboard = false, MenuSetting setting = MenuSetting.None) =>
        new(label, action, Setting: setting, TakesKeyboard: takesKeyboard);

    private static MenuBarItem VoiceChoice(int voice) => new($"Voice {voice}", Voice: voice);

    private static MenuBarItem TrackLineItem(string label, string trackLine, bool takesKeyboard = false) => new(label, TrackLine: trackLine, TakesKeyboard: takesKeyboard);
}
