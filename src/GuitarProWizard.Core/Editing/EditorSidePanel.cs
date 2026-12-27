using System.Globalization;
using GuitarProWizard.Core.Editing.PianoRoll;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>The fields of the Editor's side panel: this note, the track and the bar under the cursor.</summary>
public enum PanelField
{
    String,
    Fret,

    /// <summary>The note name ("Bb") as the bar's key spells it, or the drum ("Snare") on a drum track.</summary>
    Pitch,

    /// <summary>The octave the note sounds in, C4 = middle C; empty on a drum track.</summary>
    Octave,
    Length,
    Velocity,
    TrackName,
    Instrument,
    Tuning,
    Capo,
    TimeSignature,
    /// <summary>The root of the bar's key ("D"); <see cref="KeyQuality"/> holds Major or Minor.</summary>
    Key,
    KeyQuality,
    Repeat,

    /// <summary>How often the repeat that ends on the bar plays; empty on a bar without a repeat end.</summary>
    RepeatPlays,
    Tempo,
}

/// <summary>
/// What the Editor's side panel shows and does, on one <see cref="EditorScreen"/>: the value of each field for the note,
/// track and bar under the cursor, which field a click on a mark opens, and the command a changed value runs (through the
/// history, so Undo restores it). Values are plain text, as the panel's boxes hold them; a refused change says why in words.
/// </summary>
public sealed class EditorSidePanel(EditorScreen screen, EditorToolbar toolbar)
{
    public const string NoCapo = "None";
    public const string RepeatNone = "None";
    public const string RepeatStart = "Starts here";
    public const string RepeatEnd = "Ends here";
    public const string RepeatBoth = "Starts and ends here";
    private const string RepeatStartsHere = "The repeat starts here. Go to its last bar and choose Ends here.";
    private const string NoPlays = "Only a bar with a repeat end has a number of plays.";

    private const int HighestCapo = 12;
    private const int NewRepeatPlays = 2;
    internal const string TempoFormat = "0.##";
    private const string NoNote = "Place the cursor on a note first.";
    private const string NoTechnique = "None";
    private const int LowestOctave = 0;
    private const int HighestOctave = 9;

    private static readonly IReadOnlyList<string> OctaveChoices =
        [.. Enumerable.Range(LowestOctave, HighestOctave - LowestOctave + 1).Select(octave => octave.ToString(CultureInfo.InvariantCulture))];
    internal const string NoTempo = "Type a tempo in beats per minute, for example 120 or 92.5.";

    /// <summary>
    /// The bar on which "Starts here" wrote, or took over, a repeat end that only holds the place until "Ends here" is chosen. The bar itself, not its
    /// number, so bars put in before it change nothing; whether it still holds the place is read from its signs each time.
    /// </summary>
    private MasterBar? standInBar;

    private const int MostRecentTimeSignatures = 5;

    private readonly EditorSettings ownSettings = new();
    private Func<EditorSettings>? settingsSource;

    /// <summary>The Editor's settings as they are now: the time signatures used last are kept there. Without one the panel keeps its own.</summary>
    public Func<EditorSettings> SettingsSource
    {
        get => settingsSource ?? (() => ownSettings);
        set => settingsSource = value;
    }

    /// <summary>The selected notes while <see cref="Read"/> reads the fields, else null.</summary>
    private List<Note>? notesOfRefresh;

    public static readonly IReadOnlyList<string> RepeatChoices = [RepeatNone, RepeatStart, RepeatEnd, RepeatBoth];

    /// <summary>
    /// The Instrument list: the sounds of the New song dialog's short list on top, then the other General MIDI sounds, each once and
    /// under the name the track list and the Sound window use.
    /// </summary>
    public static readonly IReadOnlyList<string> InstrumentNames =
        [.. NewSongChoices.PitchedInstruments.Select(choice => InstrumentFamilies.SoundName(choice.Program)),
            .. InstrumentFamilies.SoundNames.Where((_, program) => NewSongChoices.PitchedInstruments.All(choice => choice.Program != program))];

    private static readonly (string Name, Duration Length)[] Lengths =
        [("Whole", Duration.Whole), ("1/2", Duration.Half), ("1/4", Duration.Quarter), ("1/8", Duration.Eighth),
         ("1/16", Duration.Sixteenth), ("1/32", Duration.ThirtySecond), ("1/64", Duration.SixtyFourth)];

    /// <summary>The fields of the "This note" group: a change there is heard like a typed note when that switch is on.</summary>
    public static bool IsNoteField(PanelField field) => field is PanelField.String or PanelField.Fret or PanelField.Length;

    /// <summary>The Tuning row is read-only: a click on the tuning mark or the menu's Tuning line opens the tuning window, not a box.</summary>
    public static bool IsChangedInWindow(PanelField field) => field == PanelField.Tuning;

    /// <summary>The field a click on this mark opens: a repeat start and a repeat end are one field.</summary>
    public static PanelField FieldOf(FieldKind kind) => kind switch
    {
        FieldKind.Tempo => PanelField.Tempo,
        FieldKind.Capo => PanelField.Capo,
        FieldKind.TimeSignature => PanelField.TimeSignature,
        FieldKind.KeySignature => PanelField.Key,
        FieldKind.Tuning => PanelField.Tuning,
        _ => PanelField.Repeat,
    };

    /// <summary>The bar the Bar group shows: the cursor's bar (the last bar when the cursor is at the end of the song).</summary>
    public int Bar => Math.Min(screen.Cursor.Bar, screen.Score.MasterBars.Count - 1);

    public string BarText => $"Bar {Bar + 1} of {screen.Score.MasterBars.Count}";

    public bool HasPreviousBar => Bar > 0;

    public bool HasNextBar => Bar < screen.Score.MasterBars.Count - 1;

    private Track CurrentTrack => screen.Score.Tracks[screen.Cursor.Track];

    private Staff CurrentStaff => screen.Cursor.CurrentStaff;

    private MasterBar CurrentMasterBar => screen.Score.MasterBars[Bar];

    private Note? CurrentNote => screen.Cursor.MatchingNote;

    /// <summary>Puts the cursor on the start of the bar a click on a mark found (and on the track of the staff it was on, when known); returns the field to open.</summary>
    public PanelField Open(FieldHit hit, int? track)
    {
        screen.Selection.Clear();
        screen.Cursor.GoToBar(hit.Bar, track);
        return FieldOf(hit.Kind);
    }

    /// <summary>Moves the cursor to the start of the bar before (steps -1) or after (+1); stays at the first and the last bar.</summary>
    public void StepBar(int steps)
    {
        screen.Selection.Clear();
        screen.Cursor.GoToBar(Math.Clamp(Bar + steps, 0, screen.Score.MasterBars.Count - 1));
    }

    /// <summary>The text of the field for the cursor's note, track and bar; "" when there is none (no note under the cursor, a track without strings).</summary>
    public string Value(PanelField field) => field switch
    {
        PanelField.String => CurrentNote is { IsStringed: true } note ? (CurrentStaff.Tuning.Count - (int)note.String + 1).ToString(CultureInfo.InvariantCulture) : "",
        PanelField.Fret => CurrentNote is { IsStringed: true } note ? ((int)note.Fret).ToString(CultureInfo.InvariantCulture) : "",
        PanelField.Length => CommonOf(LengthsShown().Select(length => Array.Find(Lengths, entry => entry.Length == length).Name ?? "")),
        PanelField.Pitch => CommonOf(PitchNotes().Select(PitchName)),
        PanelField.Octave => CommonOf(PitchNotes().Select(OctaveName)),
        PanelField.Velocity => CurrentNote is { } note ? VelocityNotes.Of(note).ToString(CultureInfo.InvariantCulture) : "",
        PanelField.TrackName => CurrentTrack.Name,
        PanelField.Instrument => InstrumentName(),
        PanelField.Tuning => CurrentStaff.IsStringed ? Tunings.NameOf(Tunings.LowToHigh(CurrentStaff), Tunings.IsBass(CurrentTrack)) : "",
        PanelField.Capo => CurrentStaff.Capo > 0 ? ((int)CurrentStaff.Capo).ToString(CultureInfo.InvariantCulture) : NoCapo,
        PanelField.TimeSignature => $"{CurrentMasterBar.TimeSignatureNumerator}/{CurrentMasterBar.TimeSignatureDenominator}",
        PanelField.Key => KeyOf(CurrentMasterBar).Root,
        PanelField.KeyQuality => KeyOf(CurrentMasterBar).Quality.ToString(),
        PanelField.Repeat => RepeatText(CurrentMasterBar),
        PanelField.RepeatPlays => CurrentMasterBar.IsRepeatEnd ? ((int)CurrentMasterBar.RepeatCount).ToString(CultureInfo.InvariantCulture) : "",
        _ => TempoInEffect().ToString(TempoFormat, CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// The value and the list of each of these fields, for one refresh of Details: the selected notes are gathered once for all of them, as a
    /// long selection takes a while to walk.
    /// </summary>
    public IReadOnlyList<(string Value, IReadOnlyList<string> Choices)> Read(IEnumerable<PanelField> fields)
    {
        notesOfRefresh = GatherPitchNotes();
        try
        {
            return fields.Select(field => (Value(field), Choices(field))).ToList();
        }
        finally
        {
            // A change of the song or the selection must be seen by the next call.
            notesOfRefresh = null;
        }
    }

    /// <summary>The notes Pitch and Octave show and change: the selected notes, or without a selection the note of the cursor. Rests are left out.</summary>
    private List<Note> PitchNotes() => notesOfRefresh ?? GatherPitchNotes();

    private List<Note> GatherPitchNotes()
    {
        if (screen.Selection.IsEmpty)
        {
            return CurrentNote is { } note ? [note] : [];
        }

        var notesByBeat = new Dictionary<Beat, List<Note>>();
        MovePlanner.CollectNotes(screen.Score, screen.Selection.ItemsInMusicOrder, notesByBeat);
        // Dead notes have no pitch: the change leaves them out unless nothing else is selected.
        if (notesByBeat.Values.Any(found => found.Any(note => !MovePlanner.IsDeadNote(note))))
        {
            MovePlanner.LeaveOutDeadNotes(notesByBeat);
        }

        return [.. notesByBeat.Values.SelectMany(found => found)];
    }

    /// <summary>The staff the Pitch and Octave lists are made for: that of the first note they change.</summary>
    private Staff PitchStaff(List<Note> notes) => notes.Count > 0 ? notes[0].Beat.Voice.Bar.Staff : CurrentStaff;

    /// <summary>The lengths the Length box speaks for: those of the selected beats, or without a selection the length the toolbar shows.</summary>
    private List<Duration> LengthsShown()
    {
        // The same beats a length change takes: a grace note has no length of its own.
        var selected = screen.Selection.Items.Select(item => item.Position).Distinct()
            .Select(position => Selection.Find(screen.Score, position)).OfType<Beat>()
            .Where(beat => beat.GraceType == GraceType.None).Select(beat => beat.Duration).ToList();
        return selected.Count > 0 ? selected : [toolbar.Length];
    }

    /// <summary>The value all of them have, or "" when they differ, so that every choice in the list is another value.</summary>
    private static string CommonOf(IEnumerable<string> values)
    {
        var different = values.Distinct().ToList();
        return different.Count == 1 ? different[0] : "";
    }

    private static string OctaveName(Note note) =>
        note.Beat.Voice.Bar.Staff.IsPercussion ? "" : KeySpelling.OctaveOf((int)note.RealValue).ToString(CultureInfo.InvariantCulture);

    /// <summary>The words a box offers for the field (a drop-down), or an empty list when the field is typed.</summary>
    public IReadOnlyList<string> Choices(PanelField field)
    {
        switch (field)
        {
            case PanelField.Pitch:
                return PitchChoices();
            case PanelField.Octave:
                return PitchStaff(PitchNotes()).IsPercussion ? [] : OctaveChoices;
            case PanelField.Length:
                return Lengths.Select(entry => entry.Name).ToList();
            case PanelField.Instrument:
                return InstrumentNames.Contains(InstrumentName()) ? InstrumentNames : [.. InstrumentNames, InstrumentName()];
            case PanelField.Key:
                string root = KeyOf(CurrentMasterBar).Root;
                return KeyPick.Roots.Contains(root) ? KeyPick.Roots : [.. KeyPick.Roots, root];
            case PanelField.KeyQuality:
                return KeyPick.Qualities.Select(quality => quality.ToString()).ToList();
            case PanelField.Repeat:
                return RepeatChoices;
            case PanelField.TimeSignature:
                return [.. SettingsSource().RecentTimeSignatures];
            default:
                return [];
        }
    }

    /// <summary>
    /// Runs the command a new value of the field needs. A new capo for a track with notes first asks <paramref name="askCapo"/> whether
    /// to keep the sound or the frets (null answer: cancel; no askCapo: keep the sound). A capo that cannot keep the sound of every
    /// note comes back as a question: <paramref name="askKeepFrets"/> gets it, and on yes the capo is set keeping the frets. A new instrument for a
    /// track with notes changes only its sound, so <paramref name="confirm"/> asks first (null asks nothing and says yes).
    /// </summary>
    public EditResult Set(PanelField field, string text, Func<string, bool>? askKeepFrets = null, Func<string, bool>? confirm = null, Func<string, TuningKeep?>? askCapo = null)
    {
        text = text.Trim();
        if (text == Value(field))
        {
            return EditResult.Done([]);
        }

        return field switch
        {
            PanelField.String => SetString(text),
            PanelField.Fret => SetFret(text),
            PanelField.Length => SetLength(text),
            PanelField.Pitch => SetPitch(text),
            PanelField.Octave => SetOctave(text),
            PanelField.Velocity => SetVelocity(text),
            PanelField.TrackName => screen.Apply(new SetTrackNameCommand(screen.Cursor.Track, text, "")),
            PanelField.Instrument => SetInstrument(text, confirm),
            PanelField.Tuning => EditResult.Refused("The tuning is changed in the tuning window."),
            PanelField.Capo => SetCapo(text, askKeepFrets, askCapo),
            PanelField.TimeSignature => SetTimeSignature(text),
            PanelField.Key => SetKey(KeyPick.Parse(text + " " + KeyOf(CurrentMasterBar).Quality)),
            PanelField.KeyQuality => SetKey(KeyPick.Parse(KeyOf(CurrentMasterBar).Root + " " + text)),
            PanelField.Repeat => SetRepeat(text),
            PanelField.RepeatPlays => SetRepeatPlays(text),
            _ => SetTempo(text),
        };
    }

    /// <summary>
    /// The Change button of the Tuning row: <paramref name="showWindow"/> shows the tuning window for the cursor's track and
    /// says whether Apply was pressed; the chosen tuning then runs through the history (one undo step).
    /// </summary>
    public EditResult ChangeTuning(Func<TuningWindowState, bool> showWindow, Func<string, bool>? askKeepFrets = null)
    {
        if (!CurrentStaff.IsStringed)
        {
            return EditResult.Refused("This track has no strings, so it has no tuning.");
        }

        var state = new TuningWindowState(screen.Score, screen.Cursor.Track, screen.Cursor.StaffIndex);
        while (showWindow(state))
        {
            var result = state.Apply(screen, askKeepFrets);
            // No answers the question, not the window: it comes back with the typed strings.
            if (!state.WasDeclined)
            {
                return result;
            }
        }

        return EditResult.Done([]);
    }

    /// <summary>The free text of the beat under the cursor, for the read-only Text line ("" when there is none).</summary>
    public string BeatText => screen.Cursor.CurrentBeat?.Text ?? "";

    /// <summary>
    /// The line under the key boxes when the staff is written in another key than the song sounds in ("" otherwise): the boxes show the key that sounds.
    /// </summary>
    public string WrittenKeyText
    {
        get
        {
            var bar = CurrentStaff.Bars[Bar];
            var written = WrittenKeySignature.Shown(bar, screen.ConcertPitch);
            if (written == bar.KeySignature)
            {
                return "";
            }

            var writtenKey = KeyPick.Of((int)written, bar.KeySignatureType == KeySignatureType.Minor);
            return $"The song sounds in {KeyOf(CurrentMasterBar).Text}; this track is written in {writtenKey.Text}.";
        }
    }

    /// <summary>
    /// The line under the Pitch and Octave boxes when the staff shows another note than the one that sounds ("" otherwise, and when the notes
    /// they speak for are shown differently).
    /// </summary>
    public string WrittenPitchText
    {
        get
        {
            var shown = PitchNotes().Select(ShownName).Distinct().ToList();
            return shown.Count == 1 && shown[0].Length > 0 ? $"The staff shows this note as {shown[0]}." : "";
        }
    }

    private string ShownName(Note note) =>
        WrittenKeySignature.NoteShown(note.Beat.Voice.Bar, (int)note.RealValue, screen.ConcertPitch) is { } written
            ? written.Name + written.Octave.ToString(CultureInfo.InvariantCulture)
            : "";

    /// <summary>The section marker of the bar under the cursor, for the read-only Section line: the letter, the name and the signs ("A Verse, Segno"); "" when the bar has none.</summary>
    public string SectionText
    {
        get
        {
            var marker = SectionMarker.Of(CurrentMasterBar);
            return string.Join(", ", new[] { $"{marker.Letter} {marker.Name}".Trim() }.Concat(marker.SignWords).Where(text => text.Length > 0));
        }
    }

    /// <summary>The Technique drop-down: every mark that suits the track and whether the note under the cursor has it (off for all when there is no note).</summary>
    public IReadOnlyList<(string Name, bool IsOn)> TechniqueMarks()
    {
        var note = CurrentNote;
        return [.. TechniqueList.Lines.Where(line => line.Suits(CurrentStaff, note)).Select(line => (line.NameFor(note), line.IsOn(note)))];
    }

    /// <summary>The words of the Technique row: the marks the note has, or "None".</summary>
    public string TechniqueSummary()
    {
        var present = TechniqueMarks().Where(mark => mark.IsOn).Select(mark => mark.Name).ToList();
        return present.Count == 0 ? NoTechnique : string.Join(", ", present);
    }

    /// <summary>
    /// Turns one mark of the note under the cursor on, or off when it has it: one undo step. A mark with a choice is turned on in its window:
    /// <paramref name="runTool"/> opens the Technique menu's tool with this id (without it such a mark is refused).
    /// </summary>
    public EditResult ToggleTechnique(string markName, Func<string, EditResult>? runTool = null)
    {
        var note = CurrentNote;
        if (note is null)
        {
            return EditResult.Refused(NoNote);
        }

        var line = TechniqueList.Lines.First(candidate => candidate.NameFor(note) == markName);
        bool isOn = line.IsOn(note);
        if (isOn || line.ToolId.Length == 0)
        {
            return screen.Apply(line.Command(note, !isOn));
        }

        return runTool is null ? EditResult.Refused("Choose it in the Technique menu.") : RunOnNote(note, () => runTool(line.ToolId));
    }

    /// <summary>A tool works on the selection, so the note under the cursor is selected while its window is open.</summary>
    private EditResult RunOnNote(Note note, Func<EditResult> run)
    {
        var kept = screen.Selection.Items.ToList();
        var anchor = screen.Selection.Anchor;
        screen.Selection.SelectNote(note);
        var result = run();
        screen.Selection.Restore(kept, anchor);
        return result;
    }

    private EditResult SetString(string text)
    {
        var note = CurrentNote;
        if (note is null)
        {
            return EditResult.Refused(NoNote);
        }

        var staff = CurrentStaff;
        if (!int.TryParse(text, CultureInfo.InvariantCulture, out int label) || label < 1 || label > staff.Tuning.Count)
        {
            return EditResult.Refused($"This track has strings 1 to {staff.Tuning.Count}.");
        }

        // The note keeps its sound: it moves to the new string with the fret that gives the same pitch.
        int target = staff.Tuning.Count - label + 1;
        if (target == (int)note.String)
        {
            return EditResult.Done([]);
        }

        if (StringPlace.Of(note, staff, target) is not { } place)
        {
            return EditResult.Refused($"String {label} cannot play this note.");
        }

        var position = BeatPosition.Of(note.Beat);
        var result = screen.Apply(MoveNoteCommand.ToPlace(position, (int)note.String, target, place));
        if (result.Success)
        {
            screen.Cursor.MoveTo(Selection.Find(screen.Score, position)!, null, target, null);
        }

        return result;
    }

    private EditResult SetFret(string text)
    {
        var note = CurrentNote;
        if (note is null)
        {
            return EditResult.Refused(NoNote);
        }

        int highest = BarRules.HighestFret(CurrentStaff);
        if (!int.TryParse(text, CultureInfo.InvariantCulture, out int fret) || fret < 0 || fret > highest)
        {
            return EditResult.Refused(FretWords(highest));
        }

        return screen.Apply(MoveNoteCommand.ToFret(BeatPosition.Of(note.Beat), (int)note.String, fret));
    }

    /// <summary>Why a fret is not entered; the fretboard pane says it too.</summary>
    internal static string FretWords(int highest) => $"A fret goes from 0 to {highest}.";

    private EditResult SetLength(string text)
    {
        var entry = Array.Find(Lengths, candidate => candidate.Name == text);
        return entry.Name is null ? EditResult.Refused("Choose a length from the list.") : toolbar.SetLength(entry.Length);
    }

    private static string PitchName(Note note)
    {
        var bar = note.Beat.Voice.Bar;
        return bar.Staff.IsPercussion ? DrumName(bar.Staff, MusicReader.SoundingPitch(note)) : KeySpelling.NameOf((int)note.RealValue, bar);
    }

    /// <summary>The drum's words in the list of the field, so that two drums with one name show which of them it is.</summary>
    private static string DrumName(Staff staff, int sound)
    {
        string words = DrumKit.ChoiceWordOf(DrumKit.PiecesOf(staff), sound);
        return words.Length > 0 ? words : DrumKit.NameOf(staff, sound);
    }

    private IReadOnlyList<string> PitchChoices()
    {
        var notes = PitchNotes();
        var staff = PitchStaff(notes);
        if (!staff.IsPercussion)
        {
            return KeySpelling.Names(notes.Count > 0 ? notes[0].Beat.Voice.Bar : staff.Bars[Bar]);
        }

        var names = DrumKit.ChoiceWords(DrumKit.PiecesOf(staff)).ToList();
        string current = notes.Count > 0 ? PitchName(notes[0]) : "";
        return current.Length == 0 || names.Contains(current) ? names : [.. names, current];
    }

    /// <summary>The notes a Pitch or Octave change works on: the selection, or the note under the cursor when nothing is selected.</summary>
    private List<SelectedItem> PitchTargets(Note note) =>
        screen.Selection.IsEmpty ? [new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note))] : [.. screen.Selection.Items];

    private EditResult SetPitch(string text)
    {
        var notes = PitchNotes();
        if (notes.Count == 0)
        {
            return EditResult.Refused(NoNote);
        }

        var note = CurrentNote ?? notes[0];
        if (PitchStaff(notes).IsPercussion)
        {
            return SetDrum(note, PitchStaff(notes), text);
        }

        int pitchClass = KeyNames.PitchClassOf(text);
        return pitchClass < 0 ? EditResult.Refused("Choose a note name from the list, like C or F#.") : screen.Apply(new SetNotePitchCommand(PitchTargets(note), pitchClass, null));
    }

    private EditResult SetOctave(string text)
    {
        var notes = PitchNotes();
        if (notes.Count == 0)
        {
            return EditResult.Refused(NoNote);
        }

        var note = CurrentNote ?? notes[0];
        if (PitchStaff(notes).IsPercussion)
        {
            return EditResult.Refused("A drum hit has no octave: choose another drum under Pitch.");
        }

        bool isGood = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int octave) && octave is >= LowestOctave and <= HighestOctave;
        return isGood ? screen.Apply(new SetNotePitchCommand(PitchTargets(note), null, octave)) : EditResult.Refused($"An octave goes from {LowestOctave} to {HighestOctave}; middle C is C4.");
    }

    /// <summary>The selected drum hits, or the one under the cursor, get another drum of the kit, in one undo step.</summary>
    private EditResult SetDrum(Note note, Staff staff, string name)
    {
        var piece = DrumKit.PieceOfWords(DrumKit.PiecesOf(staff), name);
        if (piece is null)
        {
            return EditResult.Refused("Choose a drum from the list.");
        }

        var position = BeatPosition.Of(note.Beat);
        var result = screen.Apply(new SetDrumCommand(PitchTargets(note), piece.Sound));
        // The cursor stays on the hit, now of the other drum.
        if (result.Success && Selection.Find(screen.Score, position) is { } beat && DrumHits.Find(beat, piece.Sound) is not null)
        {
            screen.Cursor.MoveTo(beat, null, null, piece.Sound);
        }

        return result;
    }

    private EditResult SetVelocity(string text)
    {
        var note = CurrentNote;
        if (note is null)
        {
            return EditResult.Refused(NoNote);
        }

        bool isGood = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int velocity)
            && velocity >= NotePerformance.MinVelocity && velocity <= NotePerformance.MaxVelocity;
        if (!isGood)
        {
            return EditResult.Refused(NotePerformance.VelocityWords);
        }

        return screen.Apply(new SetVelocityCommand([new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note))], velocity));
    }

    private EditResult SetInstrument(string text, Func<string, bool>? confirm)
    {
        // The short names of the New song window and the older capitals ("Overdriven Guitar") still name their sounds.
        var choice = NewSongChoices.PitchedInstruments.FirstOrDefault(candidate => candidate.Name == text);
        int program = choice?.Program ?? InstrumentFamilies.SoundNames.ToList().FindIndex(name => name.Equals(text, StringComparison.OrdinalIgnoreCase));
        if (program < 0)
        {
            return EditResult.Refused("Choose a sound from the list.");
        }

        bool hasNotes = !CurrentStaff.IsPercussion && SetInstrumentCommand.HasNotes(CurrentTrack);
        if (hasNotes && SetInstrumentCommand.StartingSound(CurrentTrack) == program)
        {
            return screen.Finish(EditResult.Refused("This track has this sound already."));
        }

        bool asks = confirm is not null && hasNotes;
        if (asks && !confirm!(InstrumentQuestion(CurrentTrack.Name, text)))
        {
            return EditResult.Done([]);
        }

        // With notes only the sound changes (as Sound… in the track menu does), whatever the tuning; an empty track takes the new instrument's strings too.
        int track = screen.Cursor.Track;
        return screen.Apply(hasNotes ? new ChangeSoundCommand(track, program) : new SetInstrumentCommand(track, program));
    }

    /// <summary>The question a new instrument asks for a track with notes: its strings and staff stay, only the sound changes.</summary>
    public static string InstrumentQuestion(string trackName, string instrument) =>
        $"The track {trackName} has notes, so its strings, tuning and staff stay as they are and only its sound becomes {instrument}. Change the sound?";

    /// <summary>The question a new capo asks for a track with notes.</summary>
    public static string CapoQuestion(string trackName, int capo)
    {
        string change = capo == 0 ? "comes off" : $"goes to fret {capo}";
        return $"The capo of {trackName} {change}. Keep the sound (the frets move) or keep the frets (the sound changes)?";
    }

    private EditResult SetCapo(string text, Func<string, bool>? askKeepFrets, Func<string, TuningKeep?>? askCapo)
    {
        bool isOff = text.Equals(NoCapo, StringComparison.OrdinalIgnoreCase) || text.Length == 0;
        if (!isOff && !int.TryParse(text, CultureInfo.InvariantCulture, out _))
        {
            return EditResult.Refused($"The capo goes on fret 1 to {HighestCapo}, or None.");
        }

        int capo = isOff ? 0 : int.Parse(text, CultureInfo.InvariantCulture);
        int track = screen.Cursor.Track;
        var keep = TuningKeep.Sound;
        if (askCapo is not null && MovesTheCapoUnderNotes(capo))
        {
            if (askCapo(CapoQuestion(CurrentTrack.Name, capo)) is not { } answer)
            {
                return EditResult.Refused("The capo was not changed.");
            }

            keep = answer;
        }

        var command = new SetCapoCommand(track, capo, keep, screen.Cursor.StaffIndex);
        var result = screen.Apply(command);
        if (!command.IsQuestion)
        {
            return result;
        }

        if (askKeepFrets is null || !askKeepFrets(result.Message))
        {
            return EditResult.Refused("The capo was not changed.");
        }

        return screen.Apply(new SetCapoCommand(track, capo, TuningKeep.Frets, screen.Cursor.StaffIndex));
    }

    /// <summary>True for a capo the command can set that is not the present one, on a track whose notes it concerns.</summary>
    private bool MovesTheCapoUnderNotes(int capo) =>
        capo is >= 0 and <= HighestCapo && capo != (int)CurrentStaff.Capo && CurrentStaff.IsStringed && SetInstrumentCommand.HasNotes(CurrentTrack);

    private EditResult SetTimeSignature(string text)
    {
        string[] parts = text.Split('/');
        bool isRead = parts.Length == 2 && int.TryParse(parts[0], CultureInfo.InvariantCulture, out _) && int.TryParse(parts[1], CultureInfo.InvariantCulture, out _);
        if (!isRead)
        {
            return EditResult.Refused("Write a time signature like 3/4 or 6/8.");
        }

        int beats = int.Parse(parts[0], CultureInfo.InvariantCulture);
        int unit = int.Parse(parts[1], CultureInfo.InvariantCulture);
        var result = screen.Apply(new TimeSignatureCommand(Bar, beats, unit));
        if (result.Success)
        {
            KeepTimeSignature(string.Create(CultureInfo.InvariantCulture, $"{beats}/{unit}"));
        }

        return result;
    }

    private void KeepTimeSignature(string signature)
    {
        var kept = SettingsSource().RecentTimeSignatures;
        kept.Remove(signature);
        kept.Insert(0, signature);
        if (kept.Count > MostRecentTimeSignatures)
        {
            kept.RemoveRange(MostRecentTimeSignatures, kept.Count - MostRecentTimeSignatures);
        }
    }

    private EditResult SetKey(KeyPick? pick)
    {
        if (pick is not { } key)
        {
            return EditResult.Refused("Choose a key from the lists, like G and major.");
        }

        return screen.Apply(new KeySignatureCommand(Bar, key.Key, key.IsMinor));
    }

    private EditResult SetTempo(string text) =>
        !TryReadTempo(text, out double tempo) ? EditResult.Refused(NoTempo)
        : TempoTool.IsShownInGradualChange(screen.Score, Bar, tempo) ? EditResult.Done([])
        : TempoAlready.IsThere(screen.Score, Bar, tempo) ? screen.Finish(TempoAlready.Refusal(Bar))
        : SetBarTempo(tempo);

    /// <summary>The box changes its own bar only, so the message says where the old tempo returns.</summary>
    private EditResult SetBarTempo(double tempo)
    {
        string comesBack = TempoRepeats.ComeBackSentence(screen.Score, Bar, tempo);
        var result = screen.Apply(new TempoCommand(Bar, tempo));
        return result.Success && comesBack.Length > 0 ? result with { Message = comesBack } : result;
    }

    /// <summary>Reads a typed tempo (a comma or a point for the decimals); false when the text is not a number.</summary>
    public static bool TryReadTempo(string text, out double tempo) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out tempo);

    /// <summary>
    /// Sets the repeat signs of the bar in one undo step. A repeat start needs a repeat end at or after its bar, so when
    /// there is none the bar gets the end too (a repeat of this one bar; "Ends here" on a later bar moves it on).
    /// </summary>
    private EditResult SetRepeat(string text)
    {
        if (!RepeatChoices.Contains(text))
        {
            return EditResult.Refused("Choose a repeat from the list.");
        }

        var masterBar = CurrentMasterBar;
        if (text == RepeatNone)
        {
            return TakeRepeatOff(masterBar);
        }

        bool hasLaterEnd = screen.Score.MasterBars.Skip(Bar + 1).Any(other => other.IsRepeatEnd);
        if (text == RepeatStart && masterBar.IsRepeatEnd && !hasLaterEnd && masterBar.AlternateEndings == 0)
        {
            return StartOnTheLastEnd(masterBar);
        }

        bool wantsStart = text is RepeatStart or RepeatBoth;
        bool wantsEnd = text is RepeatEnd or RepeatBoth;
        bool needsStandIn = text == RepeatStart && !masterBar.IsRepeatStart && !masterBar.IsRepeatEnd && !HasEndForAStartHere();
        wantsEnd = wantsEnd || needsStandIn;
        var movedFrom = text == RepeatEnd && !masterBar.IsRepeatEnd ? StandInToMove() : null;

        // Signs are taken away before others are put on, and the end goes on before the start, so no step leaves a start without an end.
        var steps = new List<IEditCommand>();
        if (!wantsStart && masterBar.IsRepeatStart)
        {
            steps.Add(RepeatCommand.Start(Bar, false));
        }

        if (!wantsEnd && masterBar.IsRepeatEnd)
        {
            steps.Add(RepeatCommand.End(Bar, 0));
        }

        if (movedFrom is not null)
        {
            steps.Add(RepeatCommand.CarriedEnd(Bar, (int)movedFrom.RepeatCount));
            steps.Add(RepeatCommand.End((int)movedFrom.Index, 0));
        }
        else if (wantsEnd && !masterBar.IsRepeatEnd)
        {
            steps.Add(NewEnd());
        }

        if (wantsStart && !masterBar.IsRepeatStart)
        {
            steps.Add(RepeatCommand.Start(Bar, true));
        }

        if (steps.Count == 0)
        {
            return EditResult.Done([]);
        }

        var result = screen.Apply(new EntryCommand(steps));
        if (result.Success)
        {
            RememberStandIn(masterBar, text, needsStandIn);
        }

        return result.Success && movedFrom is not null
            ? result with { Message = $"The repeat now goes from bar {movedFrom.Index + 1} to bar {Bar + 1}." }
            : result;
    }

    private const int NoBar = -1;

    /// <summary>
    /// None: both signs of the repeat go in one step (which belong together is the player's rule), so no half of it stays to repeat from somewhere
    /// else. Only the sign of this bar goes when its partner stays in use: another end of the start, or an earlier start that has no end of its own.
    /// </summary>
    private EditResult TakeRepeatOff(MasterBar masterBar)
    {
        var startOfEachEnd = RepeatPlayOrder.StartSignOfEachEnd(BarInfoReader.Read(screen.Score));
        int start = masterBar.IsRepeatStart ? Bar : startOfEachEnd.GetValueOrDefault(Bar, NoBar);
        var ends = startOfEachEnd.Where(pair => pair.Value == start).Select(pair => pair.Key).Order().ToList();
        if (ends.Count == 0)
        {
            return screen.Apply(masterBar.IsRepeatStart ? RepeatCommand.Start(Bar, false) : RepeatCommand.End(Bar, 0));
        }

        int earlierStart = masterBar.IsRepeatStart ? StartWithoutEndBefore(startOfEachEnd) : NoBar;
        if (earlierStart != NoBar)
        {
            var moved = screen.Apply(RepeatCommand.Start(Bar, false));
            return moved.Success ? moved with { Message = $"The repeat now goes from bar {earlierStart + 1} to bar {ends[^1] + 1}." } : moved;
        }

        string bars = start == ends[^1] ? $"bar {start + 1}" : $"bars {start + 1} to {ends[^1] + 1}";
        if (HasEndings(startOfEachEnd, start, ends[^1]))
        {
            return EditResult.Refused($"The repeat of {bars} has endings: take them off first (Bar menu, Ending).");
        }

        if (!masterBar.IsRepeatStart && ends.Count > 1)
        {
            return screen.Apply(RepeatCommand.End(Bar, 0));
        }

        // The start goes first, so no step leaves a start without an end.
        List<IEditCommand> steps = [RepeatCommand.Start(start, false), .. ends.Select(end => RepeatCommand.End(end, 0))];
        var result = screen.Apply(new EntryCommand(steps));
        return result.Success ? result with { Message = $"The repeat of {bars} is off." } : result;
    }

    /// <summary>The last start sign before the cursor's bar that no end belongs to; <see cref="NoBar"/> when there is none.</summary>
    private int StartWithoutEndBefore(Dictionary<int, int> startOfEachEnd) =>
        Enumerable.Range(0, Bar).Where(index => screen.Score.MasterBars[index].IsRepeatStart && !startOfEachEnd.ContainsValue(index))
            .DefaultIfEmpty(NoBar).Last();

    /// <summary>Endings of this repeat, also the one behind its last end; those of a repeat inside it are not its own.</summary>
    private bool HasEndings(Dictionary<int, int> startOfEachEnd, int start, int lastEnd)
    {
        var bars = screen.Score.MasterBars;
        return Enumerable.Range(start, Math.Min(lastEnd + 2, bars.Count) - start)
            .Where(index => !startOfEachEnd.Any(pair => pair.Value > start && pair.Value <= index && index <= pair.Key + 1))
            .Any(index => bars[index].AlternateEndings != 0);
    }

    /// <summary>An end put on a later ending is another sign of that repeat, so it plays as often as the sign before it.</summary>
    private RepeatCommand NewEnd()
    {
        var bars = screen.Score.MasterBars;
        int before = RepeatSnapshot.EndBefore(bars, Bar);
        return before < 0 ? RepeatCommand.End(Bar, NewRepeatPlays) : RepeatCommand.CarriedEnd(Bar, (int)bars[before].RepeatCount);
    }

    private void RememberStandIn(MasterBar masterBar, string text, bool isStandIn)
    {
        if (isStandIn)
        {
            standInBar = masterBar;
        }
        else if (text == RepeatBoth && masterBar == standInBar)
        {
            // A repeat of one bar that was chosen as such stays.
            standInBar = null;
        }
    }

    /// <summary>"Starts here" on the last repeat end of the song: the end stays and holds the place until "Ends here" is chosen on a later bar.</summary>
    private EditResult StartOnTheLastEnd(MasterBar masterBar)
    {
        var startSigns = RepeatPlayOrder.StartSignOfEachEnd(BarInfoReader.Read(screen.Score));
        if (!masterBar.IsRepeatStart && startSigns.TryGetValue(Bar, out int start))
        {
            return EditResult.Refused($"Bar {Bar + 1} ends the repeat of bars {start + 1} to {Bar + 1}. Take that repeat off first (None), then start the new one.");
        }

        var result = masterBar.IsRepeatStart ? EditResult.Done([]) : screen.Apply(RepeatCommand.Start(Bar, true));
        if (!result.Success)
        {
            return result;
        }

        standInBar = masterBar;
        return result with { Message = RepeatStartsHere };
    }

    /// <summary>Whether a later repeat end would close a start put on this bar: an end that belongs to a repeat starting later does not.</summary>
    private bool HasEndForAStartHere()
    {
        var startSigns = RepeatPlayOrder.StartSignOfEachEnd(BarInfoReader.Read(screen.Score));
        return screen.Score.MasterBars.Skip(Bar + 1)
            .Any(other => other.IsRepeatEnd && (!startSigns.TryGetValue((int)other.Index, out int start) || start <= Bar));
    }

    /// <summary>The bar whose stand-in end "Ends here" on the cursor's bar moves, or null.</summary>
    private MasterBar? StandInToMove()
    {
        if (standInBar is null)
        {
            return null;
        }

        int from = screen.Score.MasterBars.IndexOf(standInBar);
        if (from < 0)
        {
            standInBar = null;
            return null;
        }

        bool holdsThePlace = from < Bar && standInBar.IsRepeatStart && standInBar.IsRepeatEnd && standInBar.AlternateEndings == 0;
        bool hasSignBetween = holdsThePlace
            && screen.Score.MasterBars.Skip(from + 1).Take(Bar - from - 1).Any(other => other.IsRepeatStart || other.IsRepeatEnd);
        return holdsThePlace && !hasSignBetween ? standInBar : null;
    }

    /// <summary>A newly typed number of plays of the repeat that ends on the bar.</summary>
    private EditResult SetRepeatPlays(string text)
    {
        if (!CurrentMasterBar.IsRepeatEnd)
        {
            return EditResult.Refused(NoPlays);
        }

        // A text that is no number becomes 0 plays, which would take the sign off: it is refused with the command's sentence instead.
        bool isNumber = int.TryParse(text, CultureInfo.InvariantCulture, out int plays) && plays >= RepeatCommand.LowestCount;
        return isNumber
            ? screen.Apply(RepeatCommand.End(Bar, plays))
            : EditResult.Refused($"A repeat plays {RepeatCommand.LowestCount} to {RepeatCommand.HighestCount} times.");
    }

    private string InstrumentName()
    {
        if (CurrentStaff.IsPercussion)
        {
            return "Drums";
        }

        return InstrumentFamilies.SoundName(SetInstrumentCommand.StartingSound(CurrentTrack));
    }

    private static KeyPick KeyOf(MasterBar masterBar) =>
        KeyPick.Of((int)masterBar.KeySignature, masterBar.KeySignatureType == KeySignatureType.Minor);

    private static string RepeatText(MasterBar masterBar) => (masterBar.IsRepeatStart, masterBar.IsRepeatEnd) switch
    {
        (true, true) => RepeatBoth,
        (true, false) => RepeatStart,
        (false, true) => RepeatEnd,
        _ => RepeatNone,
    };

    /// <summary>The tempo that plays at the start of the bar.</summary>
    private double TempoInEffect() => RollPlayLine.TempoAtStartOf(screen.Score, Bar);
}
