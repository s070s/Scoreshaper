using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>The tools that are registered: each one appears in the key list, the Tools menu of the menu bar and the right-click menu.</summary>
public sealed class ToolRegistry
{
    /// <summary>The Tools menu's submenu that holds the piano roll's tools (with their groups inside), so the score groups hold score tools only.</summary>
    public const string PianoRollMenuTitle = "Piano roll";

    private readonly List<EditorTool> tools = [];
    private readonly HashSet<string> rollToolIds = [];
    private readonly HashSet<string> leftOutOfMenuIds = [];

    public IReadOnlyList<EditorTool> All => tools;

    /// <summary>The key rows of the tools, for <see cref="EditorKeys"/>.</summary>
    public IEnumerable<EditorKey> KeyRows => tools.Select(tool => tool.Key);

    /// <summary>Adds a tool. Its id and its action are its own: a second tool with either one is a mistake in the code, so it throws.</summary>
    public ToolRegistry Register(EditorTool tool)
    {
        if (tools.Any(known => known.Id == tool.Id || known.Action == tool.Action))
        {
            throw new InvalidOperationException($"The tool {tool.Id} is registered twice, or shares an action with another tool.");
        }

        tools.Add(tool);
        return this;
    }

    /// <summary>
    /// Adds a tool of the piano roll: it is listed under Tools > Piano roll. <paramref name="inMenu"/> false keeps it out of the Tools menus when it runs
    /// the same code as a score tool that is listed (its key and its place in the roll's own menus stay).
    /// </summary>
    public ToolRegistry RegisterRoll(EditorTool tool, bool inMenu = true)
    {
        Register(tool);
        rollToolIds.Add(tool.Id);
        if (!inMenu)
        {
            leftOutOfMenuIds.Add(tool.Id);
        }

        return this;
    }

    public bool IsRollTool(EditorTool tool) => rollToolIds.Contains(tool.Id);

    /// <summary>The groups of the score's tools for the Tools menu; the roll's tools with a group of the same name are in <see cref="RollMenuGroups"/>.</summary>
    public IEnumerable<IGrouping<string, EditorTool>> ScoreMenuGroups() => tools.Where(tool => !rollToolIds.Contains(tool.Id)).GroupBy(tool => tool.Group);

    /// <summary>The groups of the roll's tools for the Tools > Piano roll submenu, without the tools that are left out of the menu.</summary>
    public IEnumerable<IGrouping<string, EditorTool>> RollMenuGroups() =>
        tools.Where(tool => rollToolIds.Contains(tool.Id) && !leftOutOfMenuIds.Contains(tool.Id)).GroupBy(tool => tool.Group);

    public EditorTool? ForAction(EditorAction action) => tools.FirstOrDefault(tool => tool.Action == action);

    public EditorTool? ForId(string id) => tools.FirstOrDefault(tool => tool.Id == id);
}

/// <summary>
/// The one list of score tools. To add a tool: give it a value in <see cref="EditorAction"/> (its key row needs it), then add one
/// <c>.Register(new EditorTool(...))</c> line in <see cref="Build"/>: its words, group, key (<see cref="Key"/>), settings, preview and
/// run. The key list, the Tools menu, the right-click menu, the Shortcuts window and the on/off rule follow from that one entry.
/// </summary>
public static class EditorTools
{
    /// <summary>The heading of the tools' keys in the Shortcuts window.</summary>
    public const string KeyGroup = "Tools";

    public static readonly ToolRegistry Registry = Build();

    /// <summary>The key row of a tool, in the Shortcuts window's group for tools. <paramref name="keys"/> is a WPF key name (F5, D1).</summary>
    public static EditorKey Key(EditorAction action, string keys, bool ctrl, bool shift, string words) => new(keys, ctrl, shift, action, KeyGroup, words);

    /// <summary>The key row of a tool of the piano roll's keys: the key works only while the roll has the keyboard, and shows under the roll's heading.</summary>
    public static EditorKey RollKey(EditorAction action, string keys, string words) => new(keys, false, false, action, EditorKeys.RollGroup, words, EditorKeyScope.Roll);

    /// <summary>The key row of a tool of the piano roll's keys that is a key with Shift held (such as Shift+A); it works only while the roll has the keyboard.</summary>
    public static EditorKey RollShiftKey(EditorAction action, string keys, string words) => new(keys, false, true, action, EditorKeys.RollGroup, words, EditorKeyScope.Roll);

    /// <summary>The key row of a roll tool that has no key (menus and Find a tool only).</summary>
    public static EditorKey RollNoKey(EditorAction action, string words) => RollKey(action, EditorKeys.NoKey + action, words);

    /// <summary>Whether the tool can run now: it needs an open song, and selected music unless it says it needs only the song (or nothing).</summary>
    public static bool IsEnabled(EditorTool tool, EditorMenuState state)
    {
        if (tool.Id == RepeatLastTool.Id)
        {
            return CanRepeat(state);
        }

        return tool.Needs == ToolNeeds.Nothing || (state.HasSong && HasItsMusic(tool, state) && (tool.Id != RollLaneTools.PasteId || state.HasLaneValues));
    }

    // Repeat last tool needs what the tool it repeats needs.
    private static bool CanRepeat(EditorMenuState state) =>
        state.HasSong && state.LastToolNeeds is { } needs && (needs != ToolNeeds.Selection || state.HasSelection);

    // A mark of the Technique menu takes the selection or what is under the cursor; another tool the selection, or only the song.
    private static bool HasItsMusic(EditorTool tool, EditorMenuState state) =>
        TechniqueMenu.WorksOnTheCursorsNote(tool.Id)
            ? state.HasSelection || state.HasItemUnderCursor
            : tool.Needs == ToolNeeds.Song || state.HasSelection;

    /// <summary>The Move to voice tool of one voice: it runs at once on the selected notes.</summary>
    private static EditorTool MoveToVoiceTool(int voiceNumber, EditorAction action) =>
        new($"move-to-voice-{voiceNumber}", $"Move to voice {voiceNumber}", BarTools.VoicesGroup,
            Key(action, EditorKeys.NoKey + action, false, false, $"Move the selected notes to voice {voiceNumber} (a rest stays where they were)"),
            (screen, _) => VoiceMoveTool.MoveRun(screen, voiceNumber));

    private static ToolRegistry Build() => new ToolRegistry()
        // Invert selection: the notes of the selected range that are not selected, or of the active track when nothing is. It changes the selection, not the song, so it has no undo step.
        .Register(new EditorTool("invert-selection", "Invert selection", "Selection",
            Key(EditorAction.InvertSelection, "I", true, false, "Select the notes that are not selected"),
            (screen, _) =>
            {
                string message = screen.Selection.Invert(screen.Score, screen.ActiveTrack, screen.ShownTracks);
                return message.Length == 0 ? EditResult.Done([]) : EditResult.Refused(message);
            })
        {
            Needs = ToolNeeds.Song,
        })
        // Select by pitch: Select All Above, Below or Between a reference pitch, in the selection or the active track, in the mode of the selection switch. It changes the selection, not the song, so it has no undo step.
        .Register(new EditorTool("select-by-pitch", "Select by pitch", "Selection",
            Key(EditorAction.SelectByPitch, "P", true, true, "Select the notes above, below or between pitches"),
            (screen, values) =>
            {
                string message = PitchSelect.RunTool(screen, values);
                return message.Length == 0 ? EditResult.Done([]) : EditResult.Refused(message);
            })
        {
            Needs = ToolNeeds.Song,
            Fields = PitchSelect.Fields,
            Preview = PitchSelect.Preview,
        })
        // Select by criteria: Select All by pitch, octave, interval, length, velocity, technique, keyswitch, rest or note, all of them together, in the selection or the active track, in the mode of the selection switch. It changes the selection, not the song, so it has no undo step.
        .Register(new EditorTool("select-by-criteria", "Select by criteria", "Selection",
            Key(EditorAction.SelectByCriteria, "H", true, true, "Select the notes that match your criteria"),
            (screen, values) =>
            {
                string message = SelectBy.RunTool(screen, values);
                return message.Length == 0 ? EditResult.Done([]) : EditResult.Refused(message);
            })
        {
            Needs = ToolNeeds.Song,
            Fields = SelectBy.Fields,
            Preview = SelectBy.Preview,
        })
        // Select on Odd/Even Beats: the notes or rests on the odd or even points of a beat or subdivision grid, counted from each bar start, inside the selection (the active track with nothing selected), in the mode of the selection switch. It changes the selection, not the song, so it has no undo step.
        .Register(new EditorTool("select-odd-even", "Select odd/even beats", "Selection",
            Key(EditorAction.SelectOddEven, "O", true, true, "Select the notes on odd or even beats"),
            (screen, values) =>
            {
                string message = GridSelect.RunTool(screen, values);
                return message.Length == 0 ? EditResult.Done([]) : EditResult.Refused(message);
            })
        {
            Needs = ToolNeeds.Song,
            Fields = GridSelect.Fields,
            Preview = GridSelect.Preview,
        })
        // Select with offset (Ctrl+Shift+L opens it set to Every Nth with Offset 0): Odd, Even or Every Nth point of a grid, starting after an offset (a number of grid steps, beats or one subdivision length) from the start of the selection; an offset longer than the selection is refused. It changes the selection, not the song, so it has no undo step.
        .Register(new EditorTool("select-with-offset", "Select with offset", "Selection",
            Key(EditorAction.SelectWithOffset, "K", true, true, "Select odd, even or every Nth beat after an offset"),
            (screen, values) =>
            {
                string message = GridSelect.RunOffset(screen, values);
                return message.Length == 0 ? EditResult.Done([]) : EditResult.Refused(message);
            })
        {
            Needs = ToolNeeds.Song,
            Fields = GridSelect.OffsetFields,
            Preview = GridSelect.PreviewOffset,
        })
        // Remap to scale: the selected notes move from one scale to another, degree by degree, from their original pitches; a beat where a note has no playable string and fret is skipped and named in the message. One undo step.
        .Register(new EditorTool("remap-scale", "Remap to scale", "Pitch",
            Key(EditorAction.RemapScale, "M", true, true, "Remap the notes to another scale"),
            ScaleRemapTool.Run)
        {
            Fields = ScaleRemapTool.Fields,
            Preview = ScaleRemapTool.Preview,
        })
        // Remap pitches: the selected notes get new pitches from a table of rules (pitch class, pitch with octave, interval), all from the original pitches; a note that lands on a same-pitch note stays separate (another string, else voice 2); a beat with no playable place is skipped and named in the message. Tables can be saved and reused. One undo step.
        .Register(new EditorTool("remap-pitches", "Remap pitches", "Pitch",
            Key(EditorAction.RemapPitches, "R", true, true, "Remap the notes' pitches by a table of rules"),
            PitchRemapTool.Run)
        {
            Fields = PitchRemapTool.Fields,
            SavedItems = PitchRemapTool.Saved,
            Found = screen => RemapRows.FoundPitches(screen.Score, screen.Selection.Items),
            FoundDrums = screen => RemapDrumsCommand.FoundSounds(screen.Score, screen.Selection.Items),
            SongChoices = DrumKit.RemapChoices,
            Preview = PitchRemapTool.Preview,
        })
        // Transpose diatonically: the selected notes move by scale steps (two steps are a third) in the song key or a chosen scale; a note outside the scale first moves up or down to a scale note; a beat with no playable place is skipped and named in the message. One undo step.
        .Register(new EditorTool("transpose-diatonically", "Transpose diatonically", "Pitch",
            Key(EditorAction.TransposeDiatonically, "T", true, true, "Move the notes up or down the scale"),
            DiatonicTransposeTool.Run)
        {
            Fields = DiatonicTransposeTool.Fields,
            Preview = DiatonicTransposeTool.Preview,
        })
        // Transpose: the selected notes move by octaves and semitones; a note keeps its string when the new fret fits, else takes a free one; a beat with no playable place is skipped and named in the message. One undo step.
        .Register(new EditorTool("transpose", "Transpose", "Pitch",
            Key(EditorAction.Transpose, "J", true, true, "Move the notes up or down, higher or lower, by semitones and octaves"),
            TransposeTool.Run)
        {
            Fields = TransposeTool.Fields,
            Preview = TransposeTool.Preview,
        })
        // Mirror pitches: the selected notes are mirrored around an axis (the first selected note or a typed pitch), by semitones or by scale steps in the song key or a chosen scale; the rhythm stays and a chord inverts note by note; a beat with no playable place is skipped and named in the message. One undo step.
        .Register(new EditorTool("invert-intervals", "Mirror pitches", Melodic.Group,
            Key(EditorAction.InvertIntervals, "I", true, true, "Mirror the notes around a pitch; the piano roll's twin is Flip upside down"),
            InvertTool.Run)
        {
            Fields = InvertTool.Fields,
            Preview = InvertTool.Preview,
        })
        // Reverse pitch only: the selected pitches are written in the reverse order onto the rhythm that stays (a chord moves as one unit); a beat with no playable place is skipped and named in the message. One undo step, no dialog.
        .Register(new EditorTool("reverse-pitch-only", "Reverse pitch only", Melodic.Group,
            Key(EditorAction.ReversePitchOnly, "Y", true, true, "Play the selected pitches backwards, rhythm kept"),
            (screen, _) => screen.Apply(new ReversePitchesCommand(screen.Selection.Items))))
        // Retrograde: the selected music is played backwards in time, notes, lengths and rests mirrored; each voice from its first to its last selected beat; bar lines and the range length stay (a beat that would cross a bar line is cut into tied pieces); ties turn round; slides, hammer-ons, pull-offs and bends are dropped and named in the message. One undo step, no dialog.
        .Register(new EditorTool("retrograde", "Retrograde", Melodic.Group,
            Key(EditorAction.Retrograde, "G", true, true, "Play the selected music backwards; the piano roll's twin is Reverse order"),
            (screen, _) => screen.Apply(new RetrogradeCommand(screen.Selection.Items))))
        // Retrograde inversion Selection: Mirror pitches (the same settings) and then Retrograde, in one undo step; a beat with no playable place is skipped and named, as are the dropped effects.
        .Register(new EditorTool("retrograde-inversion", "Retrograde inversion", Melodic.Group,
            Key(EditorAction.RetrogradeInversion, "U", true, true, "Mirror the notes around a pitch and play them backwards"),
            InvertTool.RunRetrograde)
        {
            Fields = InvertTool.Fields,
            Preview = InvertTool.Preview,
        })
        // Rotate pitches: the selected pitches turn round over the rhythm that stays, by a number of places (1 = the last pitch becomes the first, negative = the other way); a chord moves as one unit; a beat with no playable place is skipped and named in the message. One undo step.
        .Register(new EditorTool("rotate", "Rotate pitches", Melodic.Group,
            Key(EditorAction.RotatePitches, "Q", true, true, "Rotate the pitches over the rhythm"),
            RotateTool.Run)
        {
            Fields = RotateTool.Fields,
            Preview = RotateTool.Preview,
        })
        // Chord builder: every selected beat is rebuilt as the chord of the settings (root, kind, left-out tones, added interval, bass, inversion, voicing), on the track's tuning; the chord name or its Roman numeral in the song key goes above the beat; a beat that cannot play the chord is skipped and named in the message. One undo step.
        .Register(new EditorTool("chord-builder", "Chord builder", ChordBuilderTool.Group,
            Key(EditorAction.ChordBuilder, "W", true, true, "Build chords on the selected beats; the piano roll's twin is Stamp: build chord"),
            ChordBuilderTool.Run)
        {
            Fields = ChordBuilderTool.Fields,
            Preview = ChordBuilderTool.Preview,
        })
        // Harmonize: each selected note gets a diatonic third, fourth, fifth, sixth or octave above or below it, or the triad or seventh chord built on it, in the song key or a chosen scale; a beat that is already a chord is left or rebuilt from its highest note (dialog choice); a beat with no playable place is skipped and named in the message. One undo step.
        .Register(new EditorTool("harmonize", "Harmonize", ChordBuilderTool.Group,
            Key(EditorAction.Harmonize, "X", true, true, "Add harmony notes or chords to the selected notes"),
            HarmonizeTool.Run)
        {
            Fields = HarmonizeTool.Fields,
            Preview = HarmonizeTool.Preview,
        })
        // Change velocity: the selected notes get louder or softer, by points or by a percentage, kept to 1-127; the exact MIDI velocity is written (a Guitar Pro save rounds it to dynamics and warns once). One undo step.
        .Register(new EditorTool("change-velocity", "Change velocity", VelocityNotes.Group,
            Key(EditorAction.ChangeVelocity, "4", true, true, "Make the notes louder or softer"),
            ChangeVelocityTool.Run)
        {
            Fields = ChangeVelocityTool.Fields,
            Preview = ChangeVelocityTool.Preview,
        })
        // Set velocity: every selected note gets one velocity 1-127, written as the exact MIDI velocity (a Guitar Pro save rounds it to dynamics and warns once). One undo step.
        .Register(new EditorTool("set-velocity", "Set velocity", VelocityNotes.Group,
            Key(EditorAction.SetVelocity, "5", true, true, "Give the notes one velocity"),
            SetVelocityTool.Run)
        {
            Fields = SetVelocityTool.Fields,
            Preview = SetVelocityTool.Preview,
        })
        // Increase velocity / Decrease velocity: the selected notes get louder or softer by the Velocity step of All settings (10 at first), kept to 1-127, at once with no window; exact in MIDI, rounded with one warning in Guitar Pro. Also lines of the piano roll's note menu. One undo step.
        .Register(new EditorTool("increase-velocity", "Increase velocity", VelocityNotes.Group,
            Key(EditorAction.IncreaseVelocity, "Up", false, true, "Make the notes louder by the Velocity step of All settings"),
            VelocityStepTool.RunIncrease))
        .Register(new EditorTool("decrease-velocity", "Decrease velocity", VelocityNotes.Group,
            Key(EditorAction.DecreaseVelocity, "Down", false, true, "Make the notes softer by the Velocity step of All settings"),
            VelocityStepTool.RunDecrease))
        // Velocity by: the same window as Change velocity (points or percent), a second line for it beside the two quick actions.
        .Register(new EditorTool("velocity-by", "Velocity by", VelocityNotes.Group,
            Key(EditorAction.VelocityBy, EditorKeys.NoKey + EditorAction.VelocityBy, false, false, "Type an amount to make the notes louder or softer (the window of Change velocity)"),
            ChangeVelocityTool.Run)
        {
            Fields = ChangeVelocityTool.Fields,
            Preview = ChangeVelocityTool.Preview,
        })
        // Velocity ramp: a crescendo or decrescendo over the selected notes by their time, from a start to an end velocity, straight or curved, blended with the current velocities by an influence percent (0 = unchanged, 100 = the pure ramp); exact in MIDI, rounded to dynamics with one warning in Guitar Pro. One undo step.
        .Register(new EditorTool("velocity-ramp", "Velocity ramp", VelocityNotes.Group,
            Key(EditorAction.RampVelocity, "6", true, true, "Fade the notes from one velocity to another"),
            RampVelocityTool.Run)
        {
            Fields = RampVelocityTool.Fields,
            Preview = RampVelocityTool.Preview,
        })
        // Compress/expand velocity: the selected velocities are squeezed (ratio below 100 percent) or widened (above) around the average of the selection or a chosen velocity, kept to 1-127; exact in MIDI, rounded to dynamics with one warning in Guitar Pro. One undo step.
        .Register(new EditorTool("compress-velocity", "Compress/expand velocity", VelocityNotes.Group,
            Key(EditorAction.CompressVelocity, "7", true, true, "Squeeze or widen the range of the velocities"),
            CompressVelocityTool.Run)
        {
            Fields = CompressVelocityTool.Fields,
            Preview = CompressVelocityTool.Preview,
        })
        // Humanize: every selected note gets a small random change of velocity (steps, kept to 1-127), of start (ms, added to its MIDI timing offset) and of end (ms, added to its MIDI sound length); the notation stays on the grid; from a seed the dialog's Roll button replaces; exact in MIDI, rounded with one warning in Guitar Pro. Also a line of the piano roll's note menu, on the roll's selection. One undo step.
        .Register(new EditorTool("humanize", "Humanize", HumanizeNotes.Group,
            Key(EditorAction.Humanize, "8", true, true, "Make velocity, note starts and note ends slightly random (the quick version of Randomize)"),
            HumanizeTool.Run)
        {
            Fields = HumanizeTool.Fields,
            Preview = HumanizeTool.Preview,
        })
        // Randomize: each property (length, velocity, note starts, note ends, pitch) is on or off with its own amount; the selected notes change inside the amounts, from a seed the dialog's Roll button replaces. Starts, ends, length and velocity are exact MIDI values (rounded with one warning in Guitar Pro); the pitch stays playable, a beat with no playable result is skipped and listed. One undo step.
        .Register(new EditorTool("randomize", "Randomize", HumanizeNotes.Group,
            Key(EditorAction.Randomize, "9", true, true, "Randomize length, velocity, timing or pitch"),
            RandomizeTool.Run)
        {
            Fields = RandomizeTool.Fields,
            Preview = RandomizeTool.Preview,
        })
        // Chord to arpeggio: each selected chord becomes one note after the other (up, down, up-down, down-up, random from a seed or a custom order) in the chosen note length, filling exactly the chord's length; a beat that is not a chord is left, one that cannot take it is skipped and listed. One undo step.
        .Register(new EditorTool("arpeggio", "Chord to arpeggio", ArpeggioTool.Group,
            Key(EditorAction.Arpeggio, "F2", true, true, "Turn the selected chords into arpeggios"),
            ArpeggioTool.Run)
        {
            Fields = ArpeggioTool.Fields,
            SavedItems = ArpeggioTool.Saved,
            Preview = ArpeggioTool.Preview,
        })
        // Chord to strum: an upstroke or downstroke brush with a speed (Guitar Pro's brush), or none, Let ring on or off, a strum rhythm (D-DU-UDU) written as repeated chords that fill the chord's length, and the order of the strings within a strum (exact MIDI timing offsets, dropped with one warning in a Guitar Pro save); a beat that is not a chord is left, one that cannot take the rhythm is skipped and listed. One undo step.
        .Register(new EditorTool("strum", "Chord to strum", ArpeggioTool.Group,
            Key(EditorAction.Strum, "F3", true, true, "Strum the selected chords: brush, rhythm, string order"),
            StrumTool.Run)
        {
            Fields = StrumTool.Fields,
            TakingOffKey = StrumTool.TakingOffKey,
            SavedItems = StrumTool.Saved,
            Preview = StrumTool.Preview,
        })
        // To trill: the selected notes get Guitar Pro's trill mark with a second note (a scale step, a semitone or a chosen fret, on the note's string) and a speed; the MIDI file plays the two notes one after the other; a beat whose second note has no playable fret is skipped and listed. One undo step.
        .Register(new EditorTool("trill", "To trill", ArpeggioTool.Group,
            Key(EditorAction.Trill, "F4", true, true, "Turn the selected notes into trills; the piano roll's twin is Trill"),
            TrillTool.Run)
        {
            Fields = TrillTool.Fields,
            Preview = TrillTool.Preview,
        })
        // Convert to tremolo: the selected beats get Guitar Pro's tremolo picking mark at an eighth, sixteenth or thirty-second speed; the MIDI file repeats the notes at that speed through the beat; a beat as short as the speed (or needing more than 3 strokes) is skipped and listed. One undo step.
        .Register(new EditorTool("tremolo", "Convert to tremolo", ArpeggioTool.Group,
            Key(EditorAction.Tremolo, "F5", true, true, "Turn the selected notes into tremolo picking, for the whole chord; the piano roll's twin is Tremolo picking"),
            TremoloTool.Run)
        {
            Fields = TremoloTool.Fields,
            Preview = TremoloTool.Preview,
        })
        // Slides: the selected notes get a shift, legato, in-from-below, in-from-above, out-down or out-up slide mark, or lose their slides; the marks are saved with the song and the MIDI file plays them as a pitch-wheel glide; a shift or legato slide needs a note after it on the string, else the beat is skipped and listed. One undo step.
        .Register(new EditorTool("slides", "Slides", ArpeggioTool.Group,
            Key(EditorAction.Slides, "F11", true, false, "Add or remove slides on the selected notes"),
            SlideTool.Run)
        {
            Fields = SlideTool.Fields,
            Preview = SlideTool.Preview,
        })
        // Quantize: the sound of each selected note moves toward the nearest point of a grid (1/4 to 1/64, also triplets) by a strength of 0-100 percent, as the note's MIDI timing offset (so 100 percent clears the offset of a note on the grid); optionally the note ends too (as MIDI sound length) and written notes that sit off the grid (moved onto it in the notation, bar length kept; a beat that cannot be written is left and listed). Exact in MIDI, rounded with one warning in Guitar Pro. One undo step.
        .Register(new EditorTool("quantize", "Quantize", QuantizeTool.Group,
            Key(EditorAction.Quantize, "0", true, true, "Move the notes onto a grid"),
            QuantizeTool.Run)
        {
            Fields = QuantizeTool.Fields,
            Preview = QuantizeTool.Preview,
        })
        // Clear exact playback: the selected notes lose their exact MIDI start offset, sound length and velocity (Humanize, Strum, Swing and the roll's drags write them), so they play on the written grid at the velocity of their dynamic; pitch-wheel points and keyswitches stay. A Guitar Pro save keeps no exact values (it rounds them with a warning); a MIDI save keeps them, so this is the way back to the grid. No dialog, no key. One undo step.
        .Register(new EditorTool("clear-playback", "Clear exact playback", QuantizeTool.Group,
            Key(EditorAction.ClearPlayback, EditorKeys.NoKey + EditorAction.ClearPlayback, false, false, "Put the selected notes back on the written timing and velocity"),
            (screen, _) => screen.Apply(new ClearPlaybackCommand(screen.Selection.Items))))
        // Apply swing: the off-beat eighths or sixteenths of the selection start later (amount 50-75 percent; 50 = straight) as an added MIDI timing offset, the notation unchanged; a Guitar Pro save gives each swung bar the nearest triplet-feel mark and warns once. Exact in a MIDI save. One undo step.
        .Register(new EditorTool("swing", "Apply swing", QuantizeTool.Group,
            Key(EditorAction.Swing, "1", true, true, "Swing the off-beat notes; the piano roll's twin is Groove and swing"),
            SwingTool.Run)
        {
            Fields = SwingTool.Fields,
            Preview = SwingTool.Preview,
        })
        // Rhythmic displacement: the selected music moves later or earlier by a number of steps (1/4 to 1/64) inside its own range; rests fill the opened start (later) or end (earlier) when the passing music is cut off, or the passing music wraps round to the other side (a note that crosses the edge is split there); music outside the range is untouched; a beat is cut at a bar line into tied pieces; tuplets, grace notes and a tie out of the range are refused. One undo step.
        .Register(new EditorTool("displace", "Rhythmic displacement", QuantizeTool.Group,
            Key(EditorAction.Displace, "2", true, true, "Shift the music inside the selection"),
            DisplaceTool.Run)
        {
            Fields = DisplaceTool.Fields,
            Preview = DisplaceTool.Preview,
        })
        // Bend and vibrato: the selected notes get a pitch-wheel curve over their own length (direction up, down or both, bend range, depth in cents, shape sine, triangle, square, saw or envelope, cycle length, repeats, delay), as exact MIDI values: a MIDI save and a drag write the wheel after the bend range, a Guitar Pro save rounds it to the nearest bend or vibrato and warns once. The settings can be saved as a named preset, loaded, loaded with another depth, or renamed. Pitch and rhythm are untouched. One undo step.
        .Register(new EditorTool("bend-vibrato", "Bend and vibrato", BendTool.Group,
            Key(EditorAction.Bend, "F7", true, true, "Bend or vibrato the notes with a pitch-wheel curve; the piano roll's twin is Vibrato settings"),
            BendTool.Run)
        {
            Fields = BendTool.Fields,
            Preview = BendTool.Preview,
            SavedItems = BendTool.Saved,
        })
        // Pitch bend ramp: a bend amount in cents over the selected notes by their time, from a start to an end value, straight or curved, blended with the bends the notes have now by an influence percent (0 = unchanged, 100 = the pure ramp; a note with a curve keeps its shape scaled to the new amount, a note without gets a bend that holds from the middle of the note); exact in MIDI, rounded to bend or vibrato with one warning in Guitar Pro. One undo step.
        .Register(new EditorTool("bend-ramp", "Pitch bend ramp", BendTool.Group,
            Key(EditorAction.BendRamp, "F8", true, true, "Fade the bend from one amount to another; the piano roll's twin is Ramp note"),
            BendRampTool.Run)
        {
            Fields = BendRampTool.Fields,
            Preview = BendRampTool.Preview,
        })
        // Half/double time: every selected length doubles (half time) or halves (double time); the music after the selection is pushed later or pulled earlier and the bars are laid out again on the same bar lines (a beat is cut at a bar line into tied pieces, the opened end gets rests); pushed music may only leave the song's end as rests, else the change is refused; a length that cannot be written stays and is named; tuplets, grace notes and a tie out of the changed range are refused. One undo step.
        .Register(new EditorTool("half-double", "Half/double time", QuantizeTool.Group,
            Key(EditorAction.HalfDouble, "V", true, true, "Double or halve the lengths of the selection"),
            HalfDoubleTool.Run)
        {
            Fields = HalfDoubleTool.Fields,
            Preview = HalfDoubleTool.Preview,
        })
        // Map to subdivision: each selected note or chord keeps its pitches and start and becomes one beat of the chosen grid length (1/4 to 1/64, also triplets); the rest of its old length becomes rests of that length, so bars keep their length and later music stays put; a beat the grid does not fit (as long or longer, no whole number of steps, a tuplet or a grace note) is left and listed; a tied note is untied first. One undo step.
        .Register(new EditorTool("map-subdivision", "Map to subdivision", QuantizeTool.Group,
            Key(EditorAction.MapSubdivision, "F2", false, true, "Rewrite each note as one short note followed by rests"),
            MapSubdivisionTool.Run)
        {
            Fields = MapSubdivisionTool.Fields,
            Preview = MapSubdivisionTool.Preview,
        })
        // Pattern library: insert a saved note pattern (melodic or drums) at the selection, written note by note and moved into the song key or a chosen key degree by degree (drum patterns stay as they are; a note the track cannot play is left out and named); save the selected notes as a pattern in a folder; rename, move or delete a pattern; the preview lists the patterns that match the search. ScoreShaper's own patterns can be inserted but not changed. Only an insert changes the song: one undo step.
        .Register(new EditorTool("pattern-library", "Pattern library", PatternLibraryTool.Group,
            Key(EditorAction.PatternLibrary, "F9", true, true, "Insert or save a pattern from the library"),
            PatternLibraryTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = PatternLibraryTool.Fields,
            Preview = PatternLibraryTool.Preview,
            ForgottenKeys = PatternLibraryTool.ForgottenKeys,
            Question = PatternLibraryTool.Question,
            Check = PatternLibraryTool.Check,
            ChangesSong = PatternLibraryTool.ChangesSong,
        })
        // Random pattern: a random rhythm (grid, density, longest note) with random pitches (range, scale notes, chord tones of each bar's chord or any note) over the selected bars, from a seed the dialog's Roll button replaces; written into the selected bars (replaced) or a new track, as notes of the library insert (a pitch the track cannot play is never chosen); the settings can be saved to the Pattern library. One undo step.
        .Register(new EditorTool("random-pattern", "Random pattern", RandomPatternTool.Group,
            Key(EditorAction.RandomPattern, "F10", true, true, "Fill the selected bars with a random pattern"),
            RandomPatternTool.Run)
        {
            Fields = RandomPatternTool.Fields,
            SavedItems = RandomPatternTool.Saved,
            Preview = RandomPatternTool.Preview,
        })
        // Euclidean pattern: hits spread as evenly as possible over steps of one grid length with a rotation, repeated over the selected bars; each hit is a note of one step with a chosen pitch (or drum sound in a drum track), each miss a rest; written into the selected bars (replaced) or a new track; the settings can be saved to the Pattern library. One undo step.
        .Register(new EditorTool("euclid-pattern", "Euclidean pattern", EuclidTool.Group,
            Key(EditorAction.EuclidPattern, "F11", true, true, "Fill the selected bars with a Euclidean rhythm"),
            EuclidTool.Run)
        {
            Fields = EuclidTool.Fields,
            SavedItems = EuclidTool.Saved,
            Preview = EuclidTool.Preview,
        })
        // Ostinato: a motif (the first selected bar or a note pattern of the Pattern library) repeats over the selected bars and, in each bar, moves diatonically in the key to the root of that bar's chord (chord names of the song or a typed progression with names or Roman numerals; a bar without a chord takes the chord before it); written into the selected bars (replaced) or a new track; the settings can be saved to the Pattern library. One undo step.
        .Register(new EditorTool("ostinato", "Ostinato", OstinatoTool.Group,
            Key(EditorAction.Ostinato, "F12", true, true, "Repeat a motif over the bars, moved to each chord"),
            OstinatoTool.Run)
        {
            Fields = OstinatoTool.Fields,
            SavedItems = OstinatoTool.Saved,
            Preview = OstinatoTool.Preview,
        })
        // Polymeter: a cycle of steps (1/4 to 1/32) from a Euclidean rhythm, a seeded random rhythm or the first selected bar repeats over the selected bars without regard to the bar lines, so it shifts against the bar; a hit is a note of one step with a chosen pitch (or drum sound in a drum track), a miss a rest; written into the selected bars (replaced) or, as a second track, a new track that leaves the first; the settings can be saved to the Pattern library. One undo step.
        .Register(new EditorTool("polymeter", "Polymeter", PolymeterTool.Group,
            Key(EditorAction.Polymeter, "F2", true, false, "Repeat a cycle of steps against the bar lines"),
            PolymeterTool.Run)
        {
            Fields = PolymeterTool.Fields,
            SavedItems = PolymeterTool.Saved,
            Preview = PolymeterTool.Preview,
        })
        // Polyrhythm: two lines divide a beat or a bar evenly, line A into some notes and line B into others (3 against 2); a line whose notes are not a written value is written as tuplet beats (3 in 2, 2 in 3, 5, 6 or 7 in 4, 9 in 8), a ratio no tuplet can write is refused and named; one line, or both lines as two voices of the track or with line B on a new track, written into the selected bars (replaced); the settings can be saved to the Pattern library. One undo step.
        .Register(new EditorTool("polyrhythm", "Polyrhythm", PolyrhythmTool.Group,
            Key(EditorAction.Polyrhythm, "F3", true, false, "Write two lines against each other with tuplets"),
            PolyrhythmTool.Run)
        {
            Fields = PolyrhythmTool.Fields,
            SavedItems = PolyrhythmTool.Saved,
            Preview = PolyrhythmTool.Preview,
        })
        // Find scale of selection: a window (shown by the runner) with the best 5 scales for the selected notes, by the share of the notes in the scale, then the most-used root; a click sets the Fretboard pane's Scale and root. It changes no music. No key.
        .Register(new EditorTool(ScaleFinderTool.Id, "Find scale of selection", ScaleFinderTool.Group,
            Key(EditorAction.FindScale, EditorKeys.NoKey + EditorAction.FindScale, false, false, "List the 5 scales that fit the selected notes best, to show one in the Fretboard pane"),
            (_, _) => EditResult.Refused("Choose Find scale of selection… in the Tools menu to open the window."))
        {
            NoTrial = true,
            OpensOwnWindow = true,
        })
        // Chord library: a window (ChordLibraryState, shown by the runner) with the fingerings of a chord of the Chord builder's kinds on the strings of the cursor's track, found by a search within a 4-fret hand span, the easiest first; Hear strums one, a click writes it at the cursor (or the roll's play line) as one undo step. No key.
        .Register(new EditorTool(ChordLibraryTool.Id, "Chord library", ChordLibraryTool.Group,
            Key(EditorAction.ChordLibrary, EditorKeys.NoKey + EditorAction.ChordLibrary, false, false, "Show the fingerings of a chord on the strings of the track, to hear one or write it at the cursor"),
            (_, _) => EditResult.Refused("Choose Chord library… in the Tools menu to open the window."))
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            OpensOwnWindow = true,
        })
        // Tuner: a window (TunerState, shown by the runner) that listens to the microphone and shows the note and cents (-50 to +50, green within 5) against the nearest string of the cursor's track or, in Free tuning, the nearest note; each string is a button that plays its note at A4 = 440 Hz. It changes no music. No key.
        .Register(new EditorTool(TunerTool.Id, "Tuner", TunerTool.Group,
            Key(EditorAction.Tuner, EditorKeys.NoKey + EditorAction.Tuner, false, false, "Tune the strings with the microphone, or hear each string's note"),
            (_, _) => EditResult.Refused("Choose Tuner… in the Tools menu to open the window."))
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            OpensOwnWindow = true,
        })
        // Chord progression: a typed progression (Roman numerals in a key and scale such as I-vi-IV-V, or chord names) is written over the selected bars (replaced): some chords share each bar and the typed list repeats as the bars need; each chord is held, or struck on every beat or half beat, with the Chord builder's voicing and octave and its name or Roman numeral above its first beat; a chord the track cannot play is left out and named; the settings can be saved to the Pattern library. One undo step.
        .Register(new EditorTool("chord-progression", "Chord progression", ProgressionTool.Group,
            Key(EditorAction.ChordProgression, "F5", true, false, "Write a chord progression from Roman numerals"),
            ProgressionTool.Run)
        {
            Fields = ProgressionTool.Fields,
            SavedItems = ProgressionTool.Saved,
            Preview = ProgressionTool.Preview,
        })
        // Tuning: the number of strings (3-10) and the pitch of each string of the cursor's track, or a saved tuning; the notes keep their sound (frets and strings move) or their frets; notes that fit no string are listed and nothing is written; saved tunings are saved, renamed and deleted beside the built-in ones. One undo step.
        .Register(new EditorTool("tuning", "Tuning", TuningTool.Group,
            Key(EditorAction.Tuning, "F7", true, false, "Change the strings and tuning of the track"),
            TuningTool.Run)
        {
            Needs = ToolNeeds.Song,
            RunAsking = TuningTool.RunAsking,
            Fields = TuningTool.Fields,
            ForgottenKeys = TuningTool.ForgottenKeys,
            SavedItems = TuningTool.Saved,
            Preview = TuningTool.Preview,
        })
        // Refret: the selected notes keep their pitch and move to other strings and frets inside a string range and a fret area (TabPlanner picks the places); a beat moves only when all its selected notes fit, else its notes stay and the message says how many; a tied note, a harmonic and a note of a track without strings stay. Menu and Find a tool only, no key. One undo step.
        .Register(new EditorTool("refret", "Refret selected notes", RefretTool.Group,
            Key(EditorAction.Refret, EditorKeys.NoKey + EditorAction.Refret, false, false, "Move the selected notes to other strings and frets, keeping their pitch"),
            RefretTool.Run)
        {
            Fields = RefretTool.Fields,
            ForgottenKeys = RefretTool.ForgottenKeys,
            StartWith = RefretTool.StartWith,
            Preview = RefretTool.Preview,
        })
        // Apply a technique over a range: let ring or palm mute, on or off only (no strength), for the notes of the cursor's track on the chosen strings in the chosen bars; the same command as the roll's Palm mute and Let ring (one undo step, a beat that cannot take it is skipped and named). Menu and Find a tool only, no key.
        .Register(new EditorTool("technique-over-range", "Apply technique over range", TechniqueRangeTool.Group,
            Key(EditorAction.TechniqueOverRange, EditorKeys.NoKey + EditorAction.TechniqueOverRange, false, false, "Turn let ring or palm mute on or off for chosen strings and bars"),
            TechniqueRangeTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = TechniqueRangeTool.Fields,
            ForgottenKeys = TechniqueRangeTool.ForgottenKeys,
            StartWith = TechniqueRangeTool.StartWith,
            Preview = TechniqueRangeTool.Preview,
        })
        // Change instrument: the cursor's stringed track becomes a guitar, bass, ukulele, banjo or mandolin; its sound, strings and tuning follow and every note keeps its pitch (a note that cannot be played on the new strings refuses the change); the capo stays or is taken off (reset to defaults). Its line is in the Tools menu (the Track menu is full); no key. One undo step.
        .Register(new EditorTool("change-instrument", "Change instrument", TuningTool.Group,
            Key(EditorAction.ChangeInstrument, EditorKeys.NoKey + EditorAction.ChangeInstrument, false, false, "Change the track to a guitar, bass, ukulele, banjo or mandolin, keeping every note's pitch"),
            ChangeInstrumentTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = ChangeInstrumentTool.Fields,
            Preview = ChangeInstrumentTool.Preview,
        })
        // Written pitch: how many semitones higher or lower than it sounds the cursor's track is read (B flat +2, alto saxophone +9, guitar +12); only the staff drawing changes, never the notes. Its line is in the Tools menu; no key. One undo step.
        .Register(new EditorTool("written-pitch", "Written pitch", TuningTool.Group,
            Key(EditorAction.WrittenPitch, EditorKeys.NoKey + EditorAction.WrittenPitch, false, false, "Read the track higher or lower than it sounds, as a transposing instrument is written"),
            WrittenPitchTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = WrittenPitchTool.Fields,
            StartWith = WrittenPitchTool.StartWith,
            Preview = WrittenPitchTool.Preview,
        })
        // Pitch range: the lowest and highest note of the cursor's track (or the instrument's default again); notes outside it are drawn red and an edit that leaves notes outside it warns and lists them. One undo step.
        .Register(new EditorTool("pitch-range", "Pitch range", TuningTool.Group,
            Key(EditorAction.PitchRange, "F8", true, false, "Set the lowest and highest note of the track"),
            PitchRangeTool.Run)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true, // the red notes are the track's range, drawn after OK, so the Show the change box would do nothing
            Fields = PitchRangeTool.Fields,
            StartWith = PitchRangeTool.StartWith,
            Preview = PitchRangeTool.Preview,
        })
        // Keyswitch: a map from playing techniques to the MIDI notes of a sample library (Palm mute=C1, Staccato=D1) gives the selected notes of the cursor's track the keyswitch of their technique, with a lead time; a MIDI save and a drag write the keyswitch note just before the note, a Guitar Pro save keeps only the technique marking; keyswitches can be removed, the track's map set alone, and maps saved, renamed and deleted by name. One undo step.
        .Register(new EditorTool("keyswitch", "Keyswitch", KeyswitchTool.Group,
            Key(EditorAction.Keyswitch, "F10", true, false, "Add keyswitch notes from a technique map"),
            KeyswitchTool.Run)
        {
            Needs = ToolNeeds.Song, // Only set the track's map touches no note; Add and Remove refuse with a sentence when no note is selected
            Fields = KeyswitchTool.Fields,
            SavedItems = KeyswitchTool.Saved,
            StartWith = KeyswitchTool.StartWith,
            Preview = KeyswitchTool.Preview,
        })
        // Change durations: the sound length of each selected note is set to a length (1/1 to 1/64, also triplets) or scaled by a percentage of what it sounds now, as the exact MIDI sound length (the notation stays); without overlap it stops at the next note of the staff, with overlap it may run past it (let ring in a Guitar Pro save, with one warning). One undo step.
        .Register(new EditorTool("change-durations", "Change durations", NoteLength.Group,
            Key(EditorAction.ChangeDurations, "F3", false, true, "Set or scale how long the notes sound; the piano roll's twin is Fixed length percent"),
            ChangeDurationTool.Run)
        {
            Fields = ChangeDurationTool.Fields,
            Preview = ChangeDurationTool.Preview,
        })
        // Shorten by: every selected beat gets its own written length less the amount (a note value, milliseconds at the tempo, or a percentage of its own length), written as the closest valid note value (dots included); the start stays and the time left becomes rests, as in Halve lengths. One undo step.
        .Register(new EditorTool("shorten-by", "Shorten by", NoteLength.Group,
            Key(EditorAction.ShortenBy, EditorKeys.NoKey + EditorAction.ShortenBy, false, false, "Make the selected notes shorter by a note value, milliseconds or a percentage; the piano roll's twin is Shorten by (piano roll)"),
            LengthByTool.RunShorten)
        {
            Fields = LengthByTool.ShortenFields,
            Preview = LengthByTool.PreviewShorten,
        })
        // Lengthen by: every selected beat gets its own written length plus the amount, written as the closest valid note value (dots included); the music after it is pushed on and ties at bar lines, as in Double lengths. One undo step.
        .Register(new EditorTool("lengthen-by", "Lengthen by", NoteLength.Group,
            Key(EditorAction.LengthenBy, EditorKeys.NoKey + EditorAction.LengthenBy, false, false, "Make the selected notes longer by a note value, milliseconds or a percentage; the piano roll's twin is Lengthen by (piano roll)"),
            LengthByTool.RunLengthen)
        {
            Fields = LengthByTool.LengthenFields,
            Preview = LengthByTool.PreviewLengthen,
        })
        // Remove overlap: no selected note rings past the next note of its staff; a longer MIDI sound is cut at the next note (never below the written length) and Let ring goes off on the selected notes; the same pitch in two voices at once is left and named. No dialog. One undo step.
        .Register(new EditorTool("remove-overlap", "Remove overlap", NoteLength.Group,
            Key(EditorAction.RemoveOverlap, "F4", false, true, "Stop the notes from ringing past the next note; the piano roll's twin is Shorten overlaps"),
            (screen, _) => screen.Apply(new RemoveOverlapCommand(screen.Selection.Items))))
        // Lengthen into gaps: each selected note or chord lasts until the next note of its voice starts; the rests after it (over bar lines) are taken into its length, so notes stay where they are and the rests disappear; a length that is not one note value is written as tied pieces; tuplets and grace notes in the range are refused. No dialog. One undo step.
        .Register(new EditorTool("lengthen-gaps", "Lengthen into gaps", NoteLength.Group,
            Key(EditorAction.LengthenGaps, "F5", false, true, "Make each note last until the next note; the piano roll's twin is Legato"),
            (screen, _) => screen.Apply(new LengthenIntoGapsCommand(screen.Selection.Items))))
        // Close gaps: the rests from the first to the last selected beat of each voice are deleted and the music after them moves earlier up to the next empty bar or the song end, so the passage gets shorter; the bars are laid out again on the same bar lines (a beat is cut at a bar line into tied pieces) and the opened end gets rests; tuplets and grace notes in the range are refused. No dialog. One undo step.
        .Register(new EditorTool("close-gaps", "Close gaps", NoteLength.Group,
            Key(EditorAction.CloseGaps, "F12", true, false, "Delete the rests and pull the music earlier"),
            (screen, _) => screen.Apply(new CloseGapsCommand(screen.Selection.Items))))
        // Soloize: where selected notes of a staff sound together (a note starts before another one has ended, every voice counts, a note lasts as long as it is written) one stays and the others are taken out: the highest, lowest, loudest (MIDI velocity) or first started note (dialog, highest first); a beat that loses all its notes becomes a rest of the same length; a tied note is never taken out. One undo step.
        .Register(new EditorTool("soloize", "Soloize", NoteLength.Group,
            Key(EditorAction.Soloize, "F7", false, true, "Keep one note where notes sound together"),
            SoloizeTool.Run)
        {
            Fields = SoloizeTool.Fields,
            Preview = SoloizeTool.Preview,
        })
        // Split notes: each selected note or chord that lasts across a split point is cut there into shorter notes that together last as long as it did; the points are the cursor beat start, every beat of the bar or every grid point (1/4 to 1/64) from the bar start; the pieces are new attacks (default) or tied; a beat that cannot be cut (tied note, tuplet, grace note, drums, unwritable length) is skipped and named; the MIDI sound length of a cut note is cleared. One undo step.
        .Register(new EditorTool("split-notes", "Split notes", NoteLength.Group,
            Key(EditorAction.SplitNotes, "F11", false, true, "Cut the notes into shorter notes; the piano roll's twin is Split at grid"),
            SplitNotesTool.Run)
        {
            Fields = SplitNotesTool.Fields,
            Preview = SplitNotesTool.Preview,
        })
        // Arrange into bars: the music of the selected bars (each voice of each selected track, from its first beat to its last note) is laid out again in the bars as they are now, so bar lines fall where the time signatures say; a note over a new bar line is cut and tied, the order, the length and the rests between notes stay, bars with the last selected bar's time signature are added after it when the music is longer (in every track); tuplets, grace notes and a tie out of the range are refused. No dialog. One undo step.
        .Register(new EditorTool("arrange-bars", "Arrange into bars", BarTools.Group,
            Key(EditorAction.ArrangeBars, "F12", false, true, "Lay the music out in the bars again"),
            (screen, _) => screen.Apply(new ArrangeIntoBarsCommand(screen.Selection.Items) { SaysWhenFitting = true })))
        // Fill with rests: the empty end of every selected bar that is shorter than its time signature (each voice of each selected track) is filled with rests grouped by the time signature (beats end on beats, a longer rest starts where a rest of that length would start); full bars, bars that are too long and empty voices are left. No dialog. One undo step.
        .Register(new EditorTool("fill-rests", "Fill with rests", BarTools.Group,
            Key(EditorAction.FillRests, "4", true, false, "Fill the empty end of the bars with rests"),
            (screen, _) => screen.Apply(new FillRestsCommand(screen.Selection.Items))))
        // Repeat selected: 1 to 64 copies of the selected music (each voice of each selected track, from its first to its last selected beat) go straight after it, and the music after the selection moves on by their length, laid out again in the bars (a beat over a bar line is cut and tied); bars are added at the end of the song when needed. Only the selected tracks move. Notes, strings, frets and MIDI values are copied exactly. Tuplets and grace notes from the selection to the song end are refused. One undo step.
        .Register(new EditorTool("repeat-selected", "Repeat selected", RepeatTool.Group,
            Key(EditorAction.RepeatSelected, "5", true, false, "Put copies of the selection straight after it; the piano roll's twin is Duplicate after"),
            RepeatTool.Run)
        {
            Fields = RepeatTool.Fields,
            Preview = RepeatTool.Preview,
        })
        // Repeat last tool (Duplicate Operations): the tool that ran last (not a cancelled or refused one) runs again with the settings it last ran with, on the selection as it is now, with no dialog; one undo step. It is off until a tool has run in this session. The runner does the work (ToolRunner.RepeatLast).
        .Register(new EditorTool(RepeatLastTool.Id, "Repeat last tool", RepeatTool.Group,
            Key(EditorAction.RepeatLast, "6", true, false, "Run the last tool again on the selection"),
            RepeatLastTool.Run))
        // New track: the selected notes are copied into a new track at the end of the song (one new track for each selected track) with the same sound, strings (tuning and capo) and bars; in the bars from the first to the last selected one every other beat is a rest of the same length, the other bars are whole-bar rests; ties are not copied. A second voice and a second staff are refused; a drum track gives a new drum track with the same kit. No dialog. One undo step.
        .Register(new EditorTool("new-track", "New track", TrackTools.Group,
            Key(EditorAction.NewTrack, "N", true, true, "Copy the selection into a new track"),
            TrackTools.RunNewTrack))
        // Selection to new song: the selected music (selected tracks, bars from the first to the last selected one, only the selected notes) is saved as a new Guitar Pro song in the songs folder ("Song - bars 5-8.gp", never replacing a song) and opened in the Editor; a Guitar Pro save rounds MIDI-only values and warns once; the Demo does not save. No dialog. The open song does not change, so there is no undo step.
        .Register(new EditorTool("new-part", "Selection to new song", TrackTools.Group,
            Key(EditorAction.NewPart, "3", true, true, "Save the selection as a new song (a part of this one)"),
            TrackTools.RunNewPart))
        // Sound change: from the start of the cursor's bar the cursor's track plays the chosen General MIDI sound (an instrument change, kept by a MIDI save and, where the Guitar Pro file can hold the sound, by a Guitar Pro save); the sound's name is written above the bar. "Back to the track's sound" takes the bar's change off. The first bar and drum tracks are refused. No key. One undo step.
        .Register(new EditorTool("sound-change", "Sound change", TrackTools.Group,
            Key(EditorAction.SoundChange, EditorKeys.NoKey + EditorAction.SoundChange, false, false, "Change the track's sound from the cursor's bar on, or go back to the track's sound"),
            TrackTools.RunSoundChange)
        {
            Needs = ToolNeeds.Song,
            Fields = TrackTools.SoundChangeFields,
            StartWith = TrackTools.SoundChangeStartWith,
            Preview = TrackTools.SoundChangePreview,
        })
        // The piano roll's note operations (RollNoteTools): each builds the roll's model of the active track (staff 0, voice 0) for the selected notes and applies one RollChangeCommand, so each is one undo step. With nothing selected they refuse with "Select notes first".
        // Duplicate after: copies of the selected notes right after the selection (the next grid line), the originals kept; refused when the copies would not fit in the song.
        .RegisterRoll(new EditorTool("duplicate-after", "Duplicate after", RollNoteTools.TimingGroup,
            Key(EditorAction.DuplicateAfter, "D", true, false, "Copy the selected notes right after themselves; the score's twin is Repeat selected"),
            RollNoteTools.DuplicateAfter)
        {
            Needs = ToolNeeds.Song,
        })
        // Join notes: selected notes of the same pitch that touch or overlap become one longer note.
        .RegisterRoll(new EditorTool("join-notes", "Join notes", RollNoteTools.TimingGroup,
            RollKey(EditorAction.JoinRollNotes, "J", "Join the selected notes of one pitch into one longer note; the score's twin is Join"),
            RollNoteTools.Join)
        {
            Needs = ToolNeeds.Song,
        })
        // Split notes at the grid: each selected note longer than one grid step is cut at every grid line it crosses.
        .RegisterRoll(new EditorTool("split-at-grid", "Split at grid", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.SplitAtGrid, "Cut the selected notes into pieces of the grid step; the score's twin is Split notes"),
            RollNoteTools.SplitAtGrid)
        {
            Needs = ToolNeeds.Song,
        })
        // Legato: each selected note is stretched to the start of the next note of the voice.
        .RegisterRoll(new EditorTool("legato", "Legato", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.Legato, "Stretch each selected note to the start of the next one; the score's twin is Lengthen into gaps"),
            RollNoteTools.Legato)
        {
            Needs = ToolNeeds.Song,
        })
        // Shorten overlaps: a selected note that runs into the next note of the same pitch ends where that note starts.
        .RegisterRoll(new EditorTool("shorten-overlaps", "Shorten overlaps", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.ShortenOverlaps, "Cut notes that overlap the next note of the same pitch; the score's twin is Remove overlap"),
            RollNoteTools.ShortenOverlaps)
        {
            Needs = ToolNeeds.Song,
        })
        // Set length: every selected note gets one exact length (a grid step by default; the dialog's choice is kept).
        .RegisterRoll(new EditorTool("set-length", "Set length", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.SetLength, "Give the selected notes one exact length"),
            RollNoteTools.SetLength)
        {
            Needs = ToolNeeds.Song,
            Fields = RollNoteTools.LengthFields,
            Preview = RollNoteTools.PreviewLength,
        })
        // Set pitch: every selected note gets one typed pitch; its string is chosen again; not on a drum track.
        .RegisterRoll(new EditorTool("set-pitch", "Set pitch", RollNoteTools.PitchGroup,
            RollNoKey(EditorAction.SetPitch, "Type an exact pitch for the selected notes"),
            RollNoteTools.SetPitch)
        {
            Needs = ToolNeeds.Song,
            Fields = RollNoteTools.PitchFields,
            Preview = RollNoteTools.PreviewPitch,
        })
        // Stamp: build a chord on a selected note: each selected note becomes the root of the chosen chord (type, inversion, voicing); a note that cannot take it is left and named.
        .RegisterRoll(new EditorTool("build-chord", "Stamp: build chord", RollNoteTools.PitchGroup,
            RollNoKey(EditorAction.BuildChord, "Turn each selected note into a chord with it as the root; the score's twin is Chord builder"),
            RollNoteTools.BuildChord)
        {
            Needs = ToolNeeds.Song,
            Fields = RollNoteTools.ChordFields,
            Preview = RollNoteTools.PreviewChord,
        })
        // Remove duplicate notes: of notes on top of each other (same pitch, same start) one is kept; the selected notes, or the whole track when nothing is selected.
        .RegisterRoll(new EditorTool("remove-duplicates", "Remove duplicate notes", RollNoteTools.EditGroup,
            RollNoKey(EditorAction.RemoveDuplicates, "Delete notes that sit exactly on top of another of the same pitch (the selected notes, or the whole track when none is selected)"),
            RollNoteTools.RemoveDuplicates)
        {
            Needs = ToolNeeds.Song,
        })
        // Select note underneath: the hidden note under the selected one becomes the selection (a repeated click does the same). It changes the selection, not the song, so it has no undo step.
        .RegisterRoll(new EditorTool("select-underneath", "Select note underneath", RollNoteTools.SelectionGroup,
            RollNoKey(EditorAction.SelectUnderneath, "Pick the hidden note under the selected one"),
            RollNoteTools.SelectUnderneath)
        {
            Needs = ToolNeeds.Song,
        })
        // The piano roll's copy, flip, re-time and gate commands (RollEditTools): each is one undo step, and the changed or new notes are the selection afterwards.
        // Duplicate before: copies of the selected notes right before the selection (as far back as the selection is long); the originals are kept; refused when the copies would start before the song.
        .RegisterRoll(new EditorTool("duplicate-before", "Duplicate before", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.DuplicateBefore, "Copy the selected notes right before themselves"),
            RollEditTools.DuplicateBefore)
        {
            Needs = ToolNeeds.Song,
        })
        // Duplicate into time: the selected notes are copied one after the other until they fill the time selected on the roll's ruler.
        .RegisterRoll(new EditorTool("duplicate-into-time", "Duplicate into time", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.DuplicateIntoTimeSelection, "Copy the selected notes so they fill the time selected in the ruler"),
            RollEditTools.DuplicateIntoTimeSelection)
        {
            Needs = ToolNeeds.Song,
        })
        // Flip upside down: the pitches of the selected notes are mirrored around their middle; not on a drum track.
        .RegisterRoll(new EditorTool("flip-upside-down", "Flip upside down", RollNoteTools.PitchGroup,
            RollNoKey(EditorAction.FlipUpsideDown, "Mirror the pitches of the selected notes around their middle; the score's twin is Mirror pitches"),
            RollEditTools.FlipUpsideDown)
        {
            Needs = ToolNeeds.Song,
        })
        // Reverse order: the order of the selected notes in time is reversed.
        .RegisterRoll(new EditorTool("flip-back-to-front", "Reverse order", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.FlipBackToFront, "Reverse the order of the selected notes in time; the score's twin is Retrograde"),
            RollEditTools.FlipBackToFront)
        {
            Needs = ToolNeeds.Song,
        })
        // Stretch to tempo: the selection played at the source tempo is re-timed to the song's tempo; the source tempo is asked each time.
        .RegisterRoll(new EditorTool("stretch-to-tempo", "Stretch to tempo", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.StretchToTempo, "Re-time the selected notes from a source tempo to the song's tempo"),
            RollEditTools.StretchToTempo)
        {
            Needs = ToolNeeds.Song,
            Fields = RollEditTools.TempoFields,
            Preview = RollEditTools.PreviewStretch,
        })
        // Exact timing nudge: the selected notes move by milliseconds, ticks, grid steps or to an exact bar.beat.tick; the exact place is kept for MIDI only (a Guitar Pro save rounds it and warns).
        .RegisterRoll(new EditorTool("exact-nudge", "Exact timing nudge", RollNoteTools.TimingGroup,
            RollShiftKey(EditorAction.ExactTimingNudge, "A", "Move the selected notes by an exact time"),
            RollEditTools.ExactNudge)
        {
            Needs = ToolNeeds.Song,
            Fields = RollEditTools.NudgeFields,
            Preview = RollEditTools.PreviewNudge,
        })
        // Fixed length percent: the selected notes sound a percentage of their written length, from staccato to legato.
        .RegisterRoll(new EditorTool("fixed-length-percent", "Fixed length percent", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.FixedLengthPercent, "Make the selected notes a percentage of their written length; the score's twin is Change durations"),
            RollEditTools.SetGate)
        {
            Needs = ToolNeeds.Song,
            Fields = RollEditTools.PercentFields,
            Preview = RollEditTools.PreviewGate,
        })
        // Shorten by (piano roll): every selected note gets its own length less the amount (grid steps, milliseconds at the tempo, or a percentage of its own length), as the Set length operation writes it. One undo step.
        .RegisterRoll(new EditorTool("roll-shorten-by", "Shorten by (piano roll)", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.RollShortenBy, "Make the selected notes shorter by grid steps, milliseconds or a percentage; the score's twin is Shorten by"),
            RollLengthByTool.RunShorten)
        {
            Needs = ToolNeeds.Song,
            Fields = RollLengthByTool.ShortenFields,
            Preview = RollLengthByTool.PreviewShorten,
        })
        // Lengthen by (piano roll): every selected note gets its own length plus the amount, as the Set length operation writes it. One undo step.
        .RegisterRoll(new EditorTool("roll-lengthen-by", "Lengthen by (piano roll)", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.RollLengthenBy, "Make the selected notes longer by grid steps, milliseconds or a percentage; the score's twin is Lengthen by"),
            RollLengthByTool.RunLengthen)
        {
            Needs = ToolNeeds.Song,
            Fields = RollLengthByTool.LengthenFields,
            Preview = RollLengthByTool.PreviewLengthen,
        })
        // The piano roll's guitar and bass operations (RollGuitarTools): each works on the selected notes of the active track as the roll edits it and is one undo step; on a track without strings they refuse.
        // Change string up / down: each selected note moves to the next string above or below that can play its pitch; the pitch and time stay.
        .RegisterRoll(new EditorTool("change-string-up", "Change string up", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.ChangeStringUp, "Move the selected notes to the next higher string (as in the tab), same pitch"),
            RollGuitarTools.ChangeStringUp)
        {
            Needs = ToolNeeds.Song,
        })
        .RegisterRoll(new EditorTool("change-string-down", "Change string down", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.ChangeStringDown, "Move the selected notes to the next lower string (as in the tab), same pitch"),
            RollGuitarTools.ChangeStringDown)
        {
            Needs = ToolNeeds.Song,
        })
        // Move to string: the selected notes go to the string typed (Guitar Pro's number, 1 = highest), keeping their pitch.
        .RegisterRoll(new EditorTool("move-to-string", "Move to string", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.MoveToString, "Move the selected notes to one string, same pitch"),
            RollGuitarTools.MoveToString)
        {
            Needs = ToolNeeds.Song,
            Fields = RollGuitarTools.StringFields,
        })
        // Set fret: the selected notes get the typed fret on their own string, so their pitch changes with it.
        .RegisterRoll(new EditorTool("set-fret", "Set fret", RollNoteTools.PitchGroup,
            RollNoKey(EditorAction.SetFret, "Type an exact fret for the selected notes"),
            RollGuitarTools.SetFret)
        {
            Needs = ToolNeeds.Song,
            Fields = RollGuitarTools.FretFields,
        })
        // Hammer-on/pull-off, Palm mute, Let ring, Dead note: each is a toggle (off when every selected note has it, else on); a hammer-on needs a note after it on the string.
        .RegisterRoll(new EditorTool("hammer-pull-off", "Hammer-on/pull-off", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.HammerPullOff, "Turn a hammer-on or pull-off on or off for the selected notes"),
            RollGuitarTools.HammerPullOff)
        {
            Needs = ToolNeeds.Song,
            HasMarkAlready = (screen, items) => RollGuitarTools.HasAlready(screen, items, RollTechnique.HammerOnPullOff),
        })
        .RegisterRoll(new EditorTool("palm-mute", "Palm mute", RollNoteTools.TechniqueGroup,
            Key(EditorAction.PalmMute, "P", false, false, "Turn palm mute on or off for the selected notes"),
            RollGuitarTools.PalmMute)
        {
            Needs = ToolNeeds.Song,
            HasMarkAlready = (screen, items) => RollGuitarTools.HasAlready(screen, items, RollTechnique.PalmMute),
        })
        .RegisterRoll(new EditorTool("let-ring", "Let ring", RollNoteTools.TechniqueGroup,
            Key(EditorAction.LetRing, "U", true, false, "Turn let ring on or off for the selected notes"),
            RollGuitarTools.LetRing)
        {
            Needs = ToolNeeds.Song,
            HasMarkAlready = (screen, items) => RollGuitarTools.HasAlready(screen, items, RollTechnique.LetRing),
        })
        .RegisterRoll(new EditorTool("dead-note", "Dead note", RollNoteTools.TechniqueGroup,
            Key(EditorAction.DeadNote, "H", true, false, "Turn the selected notes into dead (muted) notes, or back"),
            RollGuitarTools.DeadNote)
        {
            Needs = ToolNeeds.Song,
            HasMarkAlready = (screen, items) => RollGuitarTools.HasAlready(screen, items, RollTechnique.DeadNote),
        })
        // Slide (the roll's line for the Slides tool): the same settings and command as Slides, with no key.
        .RegisterRoll(new EditorTool("roll-slide", "Slide", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.RollSlide, "Add or remove a slide on the selected notes; the Tools menu has it as Slides"),
            SlideTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = SlideTool.Fields,
            Preview = SlideTool.Preview,
        }, inMenu: false)
        // Tie to next / Untie: tie a selected note to the note of the same pitch right after it, or break a tie into separate notes.
        .RegisterRoll(new EditorTool("tie-to-next", "Tie to next", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.TieToNext, "Tie the selected note to the next note of the same pitch"),
            RollGuitarTools.TieToNext)
        {
            Needs = ToolNeeds.Song,
        })
        .RegisterRoll(new EditorTool("untie", "Untie", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.Untie, "Break a tie into separate notes"),
            RollGuitarTools.Untie)
        {
            Needs = ToolNeeds.Song,
        })
        // The piano roll's rhythm and grace-note tools (RollRhythmTools): each is one undo step.
        // Chop notes: each selected note is sliced into 2 to 256 even parts (new attacks); parts shorter than a 64th note are refused. The new parts are the selection afterwards.
        .RegisterRoll(new EditorTool("chop-notes", "Chop notes", RollNoteTools.TimingGroup,
            RollKey(EditorAction.ChopNotes, "K", "Slice the selected notes into even parts; the score's twin is Split notes"),
            RollRhythmTools.ChopNotes)
        {
            Needs = ToolNeeds.Song,
            Fields = RollRhythmTools.ChopFields,
            Preview = RollRhythmTools.PreviewChop,
        })
        // Groove and swing: swing (SwingMarks.Straight to SwingMarks.Hardest), an accent on the beat and a laid-back or pushing feel over the selected notes, or the whole track when none is selected; MIDI timing and velocity only (a Guitar Pro save rounds them and warns once).
        .RegisterRoll(new EditorTool("groove-and-swing", "Groove and swing", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.GrooveAndSwing, "Give the part a swing, an accent on the beat and a feel; the score's twin is Apply swing"),
            RollRhythmTools.GrooveAndSwing)
        {
            Needs = ToolNeeds.Song,
            Fields = RollRhythmTools.GrooveFields,
            Preview = RollRhythmTools.PreviewGroove,
        })
        // Add grace note: a grace beat with a note a semitone below goes before each selected note; not on a drum track. The new grace notes are the selection afterwards.
        .RegisterRoll(new EditorTool("add-grace-note", "Add grace note", RollNoteTools.PitchGroup,
            RollNoKey(EditorAction.AddGraceNote, "Add a short note a semitone below before each selected note"),
            RollRhythmTools.AddGraceNote)
        {
            Needs = ToolNeeds.Song,
        })
        // The piano roll's view commands (RollViewTools): they change what the roll shows or plays, never the song, so they make no undo step; the roll runs them through EditorScreen.RollView and without a roll they refuse.
        .RegisterRoll(new EditorTool("loop-time-selection", "Loop selection", RollViewTools.PlaybackGroup,
            RollNoKey(EditorAction.LoopTimeSelection, "Loop the stretch of time chosen on the roll's ruler"),
            RollViewTools.LoopTimeSelection)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("clear-loop", "Clear the loop", RollViewTools.PlaybackGroup,
            RollNoKey(EditorAction.ClearLoop, "Take the loop away"),
            RollViewTools.ClearLoop)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("time-selection-starts-here", "Time selection starts here", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.TimeSelectionStartsHere, "Start the time selection at the cursor's beat, without dragging on the ruler"),
            RollViewTools.TimeSelectionStartsHere)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("time-selection-ends-here", "Time selection ends here", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.TimeSelectionEndsHere, "End the time selection after the cursor's beat, without dragging on the ruler"),
            RollViewTools.TimeSelectionEndsHere)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("taller-rows", "Taller rows", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.TallerRows, "Make the rows of the piano roll taller"),
            RollViewTools.TallerRows)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("lower-rows", "Lower rows", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.LowerRows, "Make the rows of the piano roll lower"),
            RollViewTools.LowerRows)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("taller-velocity-lane", "Taller velocity lane", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.TallerVelocityLane, "Make the velocity lane taller"),
            RollViewTools.TallerVelocityLane)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("lower-velocity-lane", "Lower velocity lane", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.LowerVelocityLane, "Make the velocity lane lower"),
            RollViewTools.LowerVelocityLane)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("stop-all-sound", "Stop all sound", RollViewTools.PlaybackGroup,
            RollNoKey(EditorAction.StopAllSound, "Stop every hanging note at once"),
            RollViewTools.StopAllSound)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("hide-empty-drum-rows", "Hide empty rows", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.HideEmptyDrumRows, "Hide the drum rows that have no hits, or show them again"),
            RollViewTools.HideEmptyDrumRows)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        // Keys and scales (FR-I05, FR-I09, FR-I10): the roll opens its key list and its off-scale list, and folds its rows to the scale; no song change.
        .RegisterRoll(new EditorTool("key-detection-top-three", "Likeliest keys", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.KeyGuesses, "Show the three likeliest keys of the notes and how sure each is"),
            RollViewTools.ShowKeyGuesses)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("out-of-scale-notes", "Off scale notes", RollNoteTools.PitchGroup,
            RollNoKey(EditorAction.OutOfScaleNotes, "List the notes outside the lit scale, to snap them in or delete them"),
            RollViewTools.ShowOutOfScaleList)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("fold-to-scale", "Fold to scale", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.FoldToScale, "Show only the rows of the lit scale, or every row again"),
            RollViewTools.ToggleFoldToScale)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        // Playback extras (FR-M09, FR-M12, FR-M23): start at a typed bar, the metronome's loudness, and tapping the tempo; none changes the notes.
        .RegisterRoll(new EditorTool("play-from-bar", "Play from bar", RollViewTools.PlaybackGroup,
            RollNoKey(EditorAction.PlayFromBar, "Start playing at a bar you type"),
            RollViewTools.PlayFromBar)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            Fields = RollViewTools.BarFields,
        })
        .RegisterRoll(new EditorTool("metronome-volume", "Metronome volume", RollViewTools.PlaybackGroup,
            RollNoKey(EditorAction.MetronomeVolume, "How loud the metronome and the count-in click"),
            RollViewTools.SetMetronomeVolume)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            Fields = RollViewTools.VolumeFields,
            StartWith = RollViewTools.StartMetronomeVolume,
        })
        // Record while playing (FR-N06): the App records what is played on the MIDI keyboard; the take is written by RollRecordTakeCommand as one undo step. It starts recording, an outside effect, so no trial.
        .RegisterRoll(new EditorTool("record-while-playing", "Record while playing", RollNoteTools.TimingGroup,
            RollNoKey(EditorAction.RecordWhilePlaying, "Play along and record what you play on the MIDI keyboard into the active track"),
            RollViewTools.ToggleRecording)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("tap-tempo", "Tap tempo", RollViewTools.PlaybackGroup,
            RollKey(EditorAction.TapTempo, "T", "Tap to the beat to set the tempo of the cursor's bar"),
            RollViewTools.TapTempo)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        // Playing notes (FR-N01, N03, N29, N22): the computer keyboard as a piano, entering its notes at the cursor, its velocity, and merging a MIDI file; the keyboard tools change no music, the entry and the merge make one undo step each.
        .RegisterRoll(new EditorTool("computer-keyboard-piano", "Keyboard piano", RollViewTools.PlaybackGroup,
            RollNoKey(EditorAction.ComputerKeyboardPiano, "Play the letter keys as two octaves of a piano; Minus and Equals move the octave"),
            RollViewTools.ToggleComputerKeyboard)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool("computer-keyboard-entry", "Keyboard entry", RollViewTools.PlaybackGroup,
            RollNoKey(EditorAction.ComputerKeyboardStepEntry, "Played keys enter notes of the grid step at the cursor and move on; keys held together enter a chord"),
            RollViewTools.ToggleKeyboardEntry)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        .RegisterRoll(new EditorTool(RollViewTools.KeyboardVelocityToolId, "Computer keyboard velocity", RollViewTools.PlaybackGroup,
            RollNoKey(EditorAction.ComputerKeyboardVelocity, "How hard the notes of the computer keyboard are played"),
            RollViewTools.SetKeyboardVelocity)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            Fields = RollViewTools.KeyboardVelocityFields,
        })
        .RegisterRoll(new EditorTool("merge-midi", "Merge MIDI", RollNoteTools.EditGroup,
            RollNoKey(EditorAction.MergeMidi, "Choose a MIDI file and add its notes to the active track"),
            RollViewTools.MergeMidiFile)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        // Pitch curves (FR-F14): hide the points of the curves to read the curves alone; no song change.
        .RegisterRoll(new EditorTool("show-hide-curve-points", "Curve points", RollViewTools.ViewGroup,
            RollShiftKey(EditorAction.ToggleCurvePoints, "P", "Show or hide the points of the pitch curves"),
            RollViewTools.ToggleCurvePoints)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        // The piano roll's pitch-curve commands (RollCurveTools): each works on the selected notes of the active track as the roll edits it and is one undo step; the curves are the exact MIDI wheel, which a Guitar Pro save rounds with one warning; on a drum staff they refuse.
        // Remove bends: the selected notes lose their bends (an exact curve, a Guitar Pro bend, a whammy-bar dip); a vibrato stays.
        .RegisterRoll(new EditorTool("remove-bends", "Remove bends", RollNoteTools.CurveGroup,
            RollNoKey(EditorAction.RemoveBends, "Make the selected notes straight again"),
            RollCurveTools.RemoveBends)
        {
            Needs = ToolNeeds.Song,
        })
        // Make note plain: every pitch curve of the selected notes goes, a vibrato too.
        .RegisterRoll(new EditorTool("bent-to-plain", "Make note plain", RollNoteTools.CurveGroup,
            RollNoKey(EditorAction.BentToPlain, "Drop a note's curve and keep a plain note"),
            RollCurveTools.BentToPlain)
        {
            Needs = ToolNeeds.Song,
        })
        // Copy curve: copies the curve of one selected note, or pastes it (stretched to each note's length) onto the selected notes.
        .RegisterRoll(new EditorTool("copy-paste-curve", "Copy curve", RollNoteTools.CurveGroup,
            RollNoKey(EditorAction.CopyCurve, "Copy one note's bend curve onto other notes"),
            RollCurveTools.CopyOrPasteCurve)
        {
            Needs = ToolNeeds.Song,
            Fields = RollCurveTools.CopyPasteFields,
            Preview = RollCurveTools.PreviewCopyPaste,
            // Copying fills a clipboard that undo does not track, so the dialog never tries it.
            NoTrial = true,
        })
        // Ramp note: a semitone glide at the start or the end of the selected notes, straight or slow or fast to start; the dialog's choices are kept.
        .RegisterRoll(new EditorTool("ramp-note", "Ramp note", RollNoteTools.CurveGroup,
            RollKey(EditorAction.RampNote, "R", "Add a pitch glide at the start or end of the selected notes; the score's twin is Pitch bend ramp"),
            RollCurveTools.RampNote)
        {
            Needs = ToolNeeds.Song,
            Fields = RollCurveTools.RampFields,
            Preview = RollCurveTools.PreviewRamp,
        })
        // Bend preset: a preset saved with the Bend and vibrato tool goes on the selected notes.
        .RegisterRoll(new EditorTool("apply-bend-preset", "Bend preset", RollNoteTools.CurveGroup,
            RollNoKey(EditorAction.ApplyBendPreset, "Give the selected notes a saved bend preset"),
            RollCurveTools.ApplyPreset)
        {
            Needs = ToolNeeds.Song,
            Fields = RollCurveTools.PresetFields,
            Preview = RollCurveTools.PreviewPreset,
        })
        // Tension curve: two neighbouring notes become one note that slides from the first pitch to the second.
        .RegisterRoll(new EditorTool("tension-curve", "Tension curve", RollNoteTools.CurveGroup,
            RollNoKey(EditorAction.TensionCurve, "Turn two neighbouring notes into one sliding note"),
            RollCurveTools.TensionCurve)
        {
            Needs = ToolNeeds.Song,
        })
        // Vibrato quick key: the selected notes get a vibrato at once, with the settings the Vibrato settings dialog last had.
        .RegisterRoll(new EditorTool("vibrato-quick-key", "Vibrato quick key", RollNoteTools.CurveGroup,
            RollKey(EditorAction.VibratoQuick, "L", "Add vibrato to the selected notes with the last vibrato settings"),
            RollCurveTools.Vibrato)
        {
            Needs = ToolNeeds.Song,
            SettingsFromTool = RollCurveTools.VibratoSettingsId,
        })
        // Vibrato settings: shape, depth, speed and fade of a vibrato, which the selected notes get; the choices are kept and the quick key uses them.
        .RegisterRoll(new EditorTool(RollCurveTools.VibratoSettingsId, "Vibrato settings", RollNoteTools.CurveGroup,
            RollShiftKey(EditorAction.VibratoSettings, "L", "Choose the shape, depth, speed and fade of a vibrato; the score's twin is Bend and vibrato"),
            RollCurveTools.Vibrato)
        {
            Needs = ToolNeeds.Song,
            Fields = RollCurveTools.VibratoFields,
            Preview = RollCurveTools.PreviewVibrato,
        })
        // Delete vibrato: the Guitar Pro vibrato marks and the drawn vibrato curves of the selected notes go; a bend stays.
        .RegisterRoll(new EditorTool("delete-vibrato", "Delete vibrato", RollNoteTools.CurveGroup,
            RollNoKey(EditorAction.DeleteVibrato, "Remove vibrato from the selected notes"),
            RollCurveTools.DeleteVibrato)
        {
            Needs = ToolNeeds.Song,
        })
        // Export selection MIDI (FR-O03, O10, O21, O22): the selected notes or the time selection, of the active track, the tracks of the selection or all tracks, as a .mid file written by the one MIDI writer with the exact values; "Notes-only" leaves every bend out. The window keeps its last choices; the Demo refuses before it asks for a file. No song change, no undo step.
        .RegisterRoll(new EditorTool("export-selection-midi", "Export selection MIDI", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.ExportSelectionMidi, "Write the selected notes, or the time selection, as a MIDI file"),
            RollMidiExportTool.Run)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            Fields = RollMidiExportTool.Fields,
        })
        // The piano roll's guitar techniques and marks (RollMarkTools): each works on the selected notes of the active track, is one undo step and is shown as small letters over the note; a drum track refuses them, and a track without strings the ones that need strings.
        // Natural harmonic: on or off for the selected notes; the note moves to the harmonic place of its string that sounds the same pitch (12th, 7th, 5th or 4th fret), else stays and sounds higher; turned off, it stays on its fret.
        .RegisterRoll(new EditorTool("natural-harmonic", "Natural harmonic", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.NaturalHarmonic, "Turn natural harmonics on (same pitch where a fret rings it, else higher) or off for the selected notes"),
            RollMarkTools.NaturalHarmonic)
        {
            Needs = ToolNeeds.Song,
            HasMarkAlready = (screen, items) => RollMarkTools.HasAlready(screen, items, RollMark.NaturalHarmonic, needsStrings: true),
        })
        // Other harmonics: the selected notes become the chosen kind (an octave above the fretted note; the pitch is kept where another fret rings it), or plain notes again.
        .RegisterRoll(new EditorTool("other-harmonics", "Other harmonics", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.OtherHarmonics, "Make the selected notes artificial, pinch or tapped harmonics (same pitch where a fret rings it, else higher)"),
            RollMarkTools.OtherHarmonic)
        {
            Needs = ToolNeeds.Song,
            Fields = RollMarkTools.OtherHarmonicFields,
        })
        // Tapping: on or off for the beats of the selected notes (a chord taps as one).
        .RegisterRoll(new EditorTool("roll-tapping", "Tapping", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.RollTapping, "Turn tapping on or off for the selected notes"),
            RollMarkTools.Tapping)
        {
            Needs = ToolNeeds.Song,
            HasMarkAlready = (screen, items) => RollMarkTools.HasAlready(screen, items, RollMark.Tapping, needsStrings: true),
        })
        // Tremolo picking: the beats of the selected notes repeat at the chosen speed, or lose it; the Editor's own Convert to tremolo does the work.
        .RegisterRoll(new EditorTool("roll-tremolo-picking", "Tremolo picking", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.RollTremoloPicking, "Set tremolo picking on the selected notes (the whole chord), or take it off; the score's twin is Convert to tremolo"),
            RollMarkTools.TremoloPicking)
        {
            Needs = ToolNeeds.Song,
            Fields = RollMarkTools.TremoloFields,
            TakingOffKey = RollMarkTools.TremoloTakingOffKey,
        })
        // Trill: the selected notes trill to a second note (a semitone up or down, or a chosen fret) at a speed, or lose the trill; the Editor's own To trill does the work.
        .RegisterRoll(new EditorTool("roll-trill", "Trill", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.RollTrill, "Turn the selected notes into trills, or take the trill off; the score's twin is To trill"),
            RollMarkTools.Trill)
        {
            Needs = ToolNeeds.Song,
            Fields = RollMarkTools.TrillFields,
        })
        // Accent: the selected notes get a normal or a heavy accent, or none.
        .RegisterRoll(new EditorTool("roll-accent", "Accent", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.RollAccent, "Give the selected notes a normal or heavy accent, or take it off"),
            RollMarkTools.Accent)
        {
            Needs = ToolNeeds.Song,
            Fields = RollMarkTools.AccentFields,
        })
        // Staccato: on or off for the selected notes.
        .RegisterRoll(new EditorTool("roll-staccato", "Staccato", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.RollStaccato, "Turn staccato on or off for the selected notes"),
            RollMarkTools.Staccato)
        {
            Needs = ToolNeeds.Song,
            HasMarkAlready = (screen, items) => RollMarkTools.HasAlready(screen, items, RollMark.Staccato, needsStrings: false),
        })
        // Pick stroke: the beats of the selected notes get a down or an up pick stroke, or none.
        .RegisterRoll(new EditorTool("pick-stroke", "Pick stroke", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.PickStroke, "Give the selected notes a down or up pick stroke, or take it off"),
            RollMarkTools.PickStroke)
        {
            Needs = ToolNeeds.Song,
            Fields = RollMarkTools.PickStrokeFields,
        })
        // Slap and pop: the beats of the selected notes get a slap or a pop (bass), or neither; either one takes tapping off.
        .RegisterRoll(new EditorTool("slap-and-pop", "Slap and pop", RollNoteTools.TechniqueGroup,
            RollNoKey(EditorAction.SlapAndPop, "Give the selected notes a slap or a pop, or take it off"),
            RollMarkTools.SlapAndPop)
        {
            Needs = ToolNeeds.Song,
            Fields = RollMarkTools.SlapAndPopFields,
        })
        // Show technique only: the notes that carry the chosen technique (any, or one) stay lit and the others step back; nothing shows every note as usual. No song change, no undo step.
        .RegisterRoll(new EditorTool("show-only-technique", "Show technique only", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.ShowOnlyTechnique, "Light the notes that carry a chosen technique and dim the others"),
            RollMarkTools.HighlightTechnique)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            Fields = RollMarkTools.HighlightFields,
        })
        // The piano roll's drum tools (RollDrumTools), each one undo step. Fill a drum row: a hit on every N-th grid step in the time selection or the whole song; the new hits are the selection afterwards.
        .Register(new EditorTool("fill-drum-row", "Fill drum row", TrackTools.Group,
            RollNoKey(EditorAction.FillDrumRow, "Put a hit on a drum row every N grid steps"),
            RollDrumTools.FillDrumRow)
        {
            Needs = ToolNeeds.Song,
            Fields = RollDrumTools.FillFields,
            SongChoices = RollDrumTools.SongChoices,
            Preview = RollDrumTools.PreviewFill,
        })
        // Flam: a short grace hit on the same drum before each selected hit, or taken away when every selected hit has one.
        .Register(new EditorTool("flam", "Flam", TrackTools.Group,
            RollNoKey(EditorAction.Flam, "Add or remove a flam on the selected drum hits"),
            RollDrumTools.Flam)
        {
            Needs = ToolNeeds.Song,
        })
        // Drum roll: the selected hits get a roll (tremolo) at the chosen speed, or lose it when every one that can has that speed.
        .Register(new EditorTool("drum-roll", "Drum roll", TrackTools.Group,
            RollNoKey(EditorAction.DrumRoll, "Add or remove a roll on the selected drum hits, for the whole beat"),
            RollDrumTools.DrumRoll)
        {
            Needs = ToolNeeds.Song,
            Fields = RollDrumTools.RollFields,
            Preview = RollDrumTools.PreviewDrumRoll,
        })
        // Hi-hat state: each selected hi-hat hit goes one step on, closed, half open, open, closed again.
        .Register(new EditorTool("hi-hat-state", "Hi-hat state", TrackTools.Group,
            RollNoKey(EditorAction.HiHatState, "Change the selected hi-hat hits to the next state: closed, half open, open"),
            RollDrumTools.HiHatState)
        {
            Needs = ToolNeeds.Song,
        })
        // Rim shot: the selected snare hits become rim shots, or plain snare hits again when every one is a rim shot.
        .Register(new EditorTool("rim-shot", "Rim shot", TrackTools.Group,
            RollNoKey(EditorAction.RimShot, "Turn the selected snare hits into rim shots, or back into plain snare hits"),
            RollDrumTools.RimShot)
        {
            Needs = ToolNeeds.Song,
        })
        // The piano roll's tools for tracks and keyboards (RollTrackTools). Move to track: the selected notes leave the active track for the typed one (not drums); one undo step.
        .Register(new EditorTool("move-to-track", "Move to track", TrackTools.Group,
            RollNoKey(EditorAction.MoveToTrack, "Move the selected notes to another track, same time and pitch"),
            RollTrackTools.MoveToTrack)
        {
            Needs = ToolNeeds.Song,
            Fields = RollTrackTools.MoveFields,
            SongChoices = RollTrackTools.SongChoices,
            StartWith = RollTrackTools.StartWith,
            Preview = RollTrackTools.PreviewMove,
            ForgottenKeys = RollTrackTools.ForgottenKeys,
            KeepForRepeat = RollTrackTools.KeepTargets,
        })
        // Sustain pedal (keyboard tracks): put the pedal down over the time selection or the selected notes, or take it away there; one undo step each.
        .RegisterRoll(new EditorTool("set-sustain-pedal", "Sustain pedal down", RollNoteTools.EditGroup,
            RollNoKey(EditorAction.SetSustainPedal, "Hold the sustain pedal down over the selected notes or the time selection"),
            RollTrackTools.SetSustainPedal)
        {
            Needs = ToolNeeds.Song,
        })
        .RegisterRoll(new EditorTool("remove-sustain-pedal", "Remove sustain pedal", RollNoteTools.EditGroup,
            RollNoKey(EditorAction.RemoveSustainPedal, "Take the sustain pedal away over the selected notes or the time selection"),
            RollTrackTools.RemoveSustainPedal)
        {
            Needs = ToolNeeds.Song,
        })
        // Rows show: the key column and the note names show the sounding pitch or the written pitch of a transposing instrument. A view setting; no undo step.
        .RegisterRoll(new EditorTool("written-pitch-rows", "Written pitch rows", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.WrittenPitchRows, "Show the written pitch of a transposing instrument in the rows, or the sounding pitch again"),
            RollViewTools.ToggleWrittenPitchRows)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        // Clear techniques: every playing technique of the selected notes goes in one undo step (texts, lyrics and the notes stay). Its line is in the Edit menu.
        .Register(new EditorTool("clear-techniques", "Clear techniques", "Techniques",
            Key(EditorAction.ClearTechniques, EditorKeys.NoKey + EditorAction.ClearTechniques, false, false, "Take every technique mark off the selected notes"),
            (screen, _) => screen.Apply(new ClearTechniquesCommand(screen.Selection.Items))))
        // Vibrato (Technique menu): the selected notes go one step along slight vibrato, wide vibrato and none; one undo step. The roll's Vibrato settings keep the drawn vibrato.
        .Register(new EditorTool("vibrato-mark", "Vibrato", "Techniques",
            Key(EditorAction.VibratoMark, EditorKeys.NoKey + EditorAction.VibratoMark, false, false, "Set slight vibrato, then wide vibrato, then none on the selected notes"),
            VibratoMarkTool.Run))
        // Slide lines of the Technique menu (the Slides tool, one kind each, with no dialog): the selected notes get the slide at once; one undo step. A shift or legato slide needs a note after it on the string, else the beat is skipped and listed.
        .Register(new EditorTool("slide-shift", "Shift slide", "Slides",
            Key(EditorAction.ShiftSlide, EditorKeys.NoKey + EditorAction.ShiftSlide, false, false, "Slide each selected note to the next note on its string, which is picked again"),
            SlideTool.RunKind(SlideKind.Shift)))
        .Register(new EditorTool("slide-legato", "Legato slide", "Slides",
            Key(EditorAction.LegatoSlide, EditorKeys.NoKey + EditorAction.LegatoSlide, false, false, "Slide each selected note to the next note on its string, which is not picked again"),
            SlideTool.RunKind(SlideKind.Legato)))
        .Register(new EditorTool("slide-in-from-below", "Slide in from below", "Slides",
            Key(EditorAction.SlideInFromBelow, EditorKeys.NoKey + EditorAction.SlideInFromBelow, false, false, "Slide into each selected note from below"),
            SlideTool.RunKind(SlideKind.InFromBelow)))
        .Register(new EditorTool("slide-in-from-above", "Slide in from above", "Slides",
            Key(EditorAction.SlideInFromAbove, EditorKeys.NoKey + EditorAction.SlideInFromAbove, false, false, "Slide into each selected note from above"),
            SlideTool.RunKind(SlideKind.InFromAbove)))
        .Register(new EditorTool("slide-out-down", "Slide out down", "Slides",
            Key(EditorAction.SlideOutDown, EditorKeys.NoKey + EditorAction.SlideOutDown, false, false, "Slide out of each selected note downwards (a fall)"),
            SlideTool.RunKind(SlideKind.OutDown)))
        .Register(new EditorTool("slide-out-up", "Slide out up", "Slides",
            Key(EditorAction.SlideOutUp, EditorKeys.NoKey + EditorAction.SlideOutUp, false, false, "Slide out of each selected note upwards (a doit)"),
            SlideTool.RunKind(SlideKind.OutUp)))
        .Register(new EditorTool("slide-none", "No slide", "Slides",
            Key(EditorAction.NoSlide, EditorKeys.NoKey + EditorAction.NoSlide, false, false, "Take every slide off the selected notes"),
            SlideTool.RunKind(SlideKind.None)))
        // Tremolo picking line of the Technique menu: the selected beats get tremolo picking at once, at the speed the Tremolo picking dialog last had (1/8, 1/16 or 1/32; the dialog is the Tools menu's); one undo step.
        .Register(new EditorTool("tremolo-picking-last", "Tremolo picking, last speed", "Techniques",
            Key(EditorAction.TremoloPickingLast, EditorKeys.NoKey + EditorAction.TremoloPickingLast, false, false, "Set tremolo picking on the selected notes (the whole chord) with the last Tremolo picking speed"),
            RollMarkTools.TremoloPicking)
        {
            Needs = ToolNeeds.Song,
            SettingsFromTool = "roll-tremolo-picking",
        })
        // Articulation lines of the Technique menu (accent, heavy accent, staccato, tenuto; drum hits too): a toggle, on for every selected note when any has none, else off; one undo step. Marcato is the heavy accent.
        .Register(new EditorTool("accent-mark", "Accent", "Techniques",
            Key(EditorAction.AccentMark, EditorKeys.NoKey + EditorAction.AccentMark, false, false, "Give the selected notes an accent, or take it off"),
            ArticulationTool.RunMark(NoteFlag.Accent))
        {
            HasMarkAlready = (screen, items) => ArticulationTool.HasAlready(screen, items, NoteFlag.Accent),
        })
        .Register(new EditorTool("heavy-accent-mark", "Heavy accent", "Techniques",
            Key(EditorAction.HeavyAccentMark, EditorKeys.NoKey + EditorAction.HeavyAccentMark, false, false, "Give the selected notes a heavy accent (marcato), or take it off"),
            ArticulationTool.RunMark(NoteFlag.HeavyAccent))
        {
            HasMarkAlready = (screen, items) => ArticulationTool.HasAlready(screen, items, NoteFlag.HeavyAccent),
        })
        .Register(new EditorTool("staccato-mark", "Staccato", "Techniques",
            Key(EditorAction.StaccatoMark, EditorKeys.NoKey + EditorAction.StaccatoMark, false, false, "Turn staccato on or off for the selected notes"),
            ArticulationTool.RunMark(NoteFlag.Staccato))
        {
            HasMarkAlready = (screen, items) => ArticulationTool.HasAlready(screen, items, NoteFlag.Staccato),
        })
        .Register(new EditorTool("tenuto-mark", "Tenuto", "Techniques",
            Key(EditorAction.TenutoMark, EditorKeys.NoKey + EditorAction.TenutoMark, false, false, "Give the selected notes a tenuto, or take it off"),
            ArticulationTool.RunMark(NoteFlag.Tenuto))
        {
            HasMarkAlready = (screen, items) => ArticulationTool.HasAlready(screen, items, NoteFlag.Tenuto),
        })
        // Grace notes dialog (Technique menu): the selected notes get up to 4 grace notes in order, an acciaccatura (before the beat) or an appoggiatura (on the beat); their length (1/8, 1/16 or 1/32) follows from how many there are; a drum hit gets grace hits on the same drum. One undo step; no key.
        .Register(new EditorTool("grace-notes", "Grace notes", "Techniques",
            Key(EditorAction.GraceNotes, EditorKeys.NoKey + EditorAction.GraceNotes, false, false, "Give the selected notes up to four grace notes: the kind and the pitch of each"),
            GraceNoteTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = GraceNoteTool.Fields,
            Preview = GraceNoteTool.Preview,
        })
        // Fingering dialog (Technique menu): one typed character per selected note, in order (a chord low to high): left hand 1 to 4 and T (1 to 5 on a piano or organ sound), 0 or O open, right hand p i m a c, - none. One undo step; no key.
        .Register(new EditorTool("fingering", "Fingering", "Techniques",
            Key(EditorAction.Fingering, EditorKeys.NoKey + EditorAction.Fingering, false, false, "Type the left-hand or right-hand finger of each selected note, one character each"),
            FingeringTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = FingeringTool.Fields,
            Preview = FingeringTool.Preview,
        })
        // Bend dialog (Technique menu, first line): the selected notes get a Guitar Pro bend (a kind of GuitarBendKind.All) of 1/4 to 3 tones, up to the track's Bend up limit; the fret stays. The graph at the top of the window draws the curve on Guitar Pro's grid (up to 3 tones, quarter-tone steps): presets, drag a point, click the line to add one, right-click a point to delete it; the type and height follow it. One undo step; key B in the score. The "Bend and vibrato" tool (curves) stays beside it.
        .Register(new EditorTool("guitar-bend", "Bend", "Techniques",
            Key(EditorAction.GuitarBend, "B", false, false, "Give the selected notes a Guitar Pro bend: its kind and its height in tones, or a curve drawn on the bend graph (Guitar Pro's key; in the piano roll B stays the Brush tool)"),
            GuitarBendTool.Run)
        {
            Fields = GuitarBendTool.Fields,
            StartWith = GuitarBendTool.StartWith,
        })
        // Shape in piano roll (Technique menu, under Bend): the roll opens on the first selected note with the Point tool; each point drag is one undo step and repaints its bar. No key.
        .Register(new EditorTool(GuitarBendTool.ShapeInRollId, "Shape in piano roll", "Techniques",
            Key(EditorAction.ShapeBendInRoll, EditorKeys.NoKey + EditorAction.ShapeBendInRoll, false, false, "Open the piano roll on the selected note to shape its bend by dragging points"),
            GuitarBendTool.ShapeInRoll))
        // Golpe, Rasgueado, Wah-wah and Barre line dialogs and the Circled string number line (Technique menu): a Guitar Pro mark of the beat of each selected note (the writer keeps them; probe SS-ED2-PROBE), None takes it off. One undo step each; no key.
        .Register(new EditorTool("golpe", "Golpe", "Techniques",
            Key(EditorAction.Golpe, EditorKeys.NoKey + EditorAction.Golpe, false, false, "Mark the beat of the selected notes as a tap of the guitar's body with the thumb or a finger, or take it off"),
            BeatMarkTools.RunGolpe)
        {
            Fields = BeatMarkTools.GolpeFields,
        })
        .Register(new EditorTool("rasgueado", "Rasgueado", "Techniques",
            Key(EditorAction.Rasgueado, EditorKeys.NoKey + EditorAction.Rasgueado, false, false, "Give the beat of the selected notes a rasgueado pattern, or take it off"),
            BeatMarkTools.RunRasgueado)
        {
            Fields = BeatMarkTools.RasgueadoFields,
        })
        .Register(new EditorTool("wah-pedal", "Wah-wah", "Techniques",
            Key(EditorAction.WahPedal, EditorKeys.NoKey + EditorAction.WahPedal, false, false, "Mark the beat of the selected notes as played with the wah pedal open or closed, or take it off"),
            BeatMarkTools.RunWah)
        {
            Fields = BeatMarkTools.WahFields,
        })
        .Register(new EditorTool("barre-line", "Barre line", "Techniques",
            Key(EditorAction.BarreLine, EditorKeys.NoKey + EditorAction.BarreLine, false, false, "Draw a full or half barre line with its fret over the beat of the selected notes, or take it off"),
            BeatMarkTools.RunBarre)
        {
            Fields = BeatMarkTools.BarreFields,
        })
        .Register(new EditorTool("string-number", "Circled string number", "Techniques",
            Key(EditorAction.StringNumber, EditorKeys.NoKey + EditorAction.StringNumber, false, false, "Show the circled string number on the selected notes, or take it off"),
            BeatMarkTools.RunStringNumber)
        {
            HasMarkAlready = (screen, items) => ArticulationTool.HasAlready(screen, items, NoteFlag.StringNumber),
        })
        // Dynamics dialog and the two hairpin lines (Technique menu, Loudness): ppp to fff or None on the beat of each selected note or rest, this voice or every voice of the staff; a hairpin from the first to the last selected note, the line again takes it off. The writer keeps them (probe EXP-010); one undo step each; no key.
        .Register(new EditorTool("dynamic", "Dynamics", VelocityNotes.Group,
            Key(EditorAction.Dynamic, EditorKeys.NoKey + EditorAction.Dynamic, false, false, "Put a dynamic mark from ppp to fff on the selected notes or rests, or take it off"),
            LoudnessTools.RunDynamic)
        {
            Fields = LoudnessTools.DynamicFields,
        })
        .Register(new EditorTool("crescendo", "Crescendo", VelocityNotes.Group,
            Key(EditorAction.Crescendo, EditorKeys.NoKey + EditorAction.Crescendo, false, false, "Draw a crescendo hairpin from the first to the last selected note and play it getting louder, or take it off"),
            LoudnessTools.RunHairpin(AlphaTab.Model.CrescendoType.Crescendo)))
        .Register(new EditorTool("diminuendo", "Diminuendo", VelocityNotes.Group,
            Key(EditorAction.Diminuendo, EditorKeys.NoKey + EditorAction.Diminuendo, false, false, "Draw a diminuendo hairpin from the first to the last selected note and play it getting softer, or take it off"),
            LoudnessTools.RunHairpin(AlphaTab.Model.CrescendoType.Decrescendo)))
        // Slur line (Technique menu, Marks): the selected notes of each voice get a slur from the first to the last (a tied end note takes the whole tie), the line again takes it off. A Guitar Pro save keeps it as a mark on each beat (probe EXP-013); no key, as S is Split note.
        .Register(new EditorTool("slur", "Slur", "Techniques",
            Key(EditorAction.Slur, EditorKeys.NoKey + EditorAction.Slur, false, false, "Slur the selected notes from the first to the last, or take the slur off"),
            SlurTool.Run))
        // Fermata dialog (Technique menu, Marks): the beat of each selected note or rest gets a short, medium or long fermata (None takes it off); playing holds the time. The writer keeps it (probe EXP-016); one undo step; no key.
        .Register(new EditorTool("fermata", "Fermata", "Techniques",
            Key(EditorAction.Fermata, EditorKeys.NoKey + EditorAction.Fermata, false, false, "Put a short, medium or long fermata on the selected notes or rests, or take it off"),
            FermataTool.Run)
        {
            Fields = FermataTool.Fields,
        })
        // Octave lines (Technique menu, Marks): 8va and 15ma (alphaTab 1.8.4 draws no 8vb or 15mb line: its score staff has only the effect band above the staff) from the first to the last selected note of each voice, over barlines too; the notes are drawn an octave (or two) lower, the sound stays; the line again takes it off. The writer keeps them (probe EXP-007); one undo step each; no key.
        .Register(new EditorTool("octave-8va", "8va", OctaveTools.Group,
            Key(EditorAction.Octave8va, EditorKeys.NoKey + EditorAction.Octave8va, false, false, "Draw an 8va line over the selected notes (written an octave lower, sounding the same), or take it off"),
            OctaveTools.Run(AlphaTab.Model.Ottavia._8va)))
        .Register(new EditorTool("octave-15ma", "15ma", OctaveTools.Group,
            Key(EditorAction.Octave15ma, EditorKeys.NoKey + EditorAction.Octave15ma, false, false, "Draw a 15ma line over the selected notes (written two octaves lower, sounding the same), or take it off"),
            OctaveTools.Run(AlphaTab.Model.Ottavia._15ma)))
        // Show accidental dialog (Technique menu, Marks): the selected notes show no sign or follow the key ("always show" is not offered: alphaTab draws no courtesy sign). A Guitar Pro save brings "none" back as a natural sign (probe RHY-021; the save check warns); brackets are not built (no field in alphaTab). One undo step; no key.
        .Register(new EditorTool("show-accidental", "Show accidental", AccidentalTool.Group,
            Key(EditorAction.ShowAccidental, EditorKeys.NoKey + EditorAction.ShowAccidental, false, false, "Show no sign on the selected notes, or leave it to the key"),
            AccidentalTool.Run)
        {
            Fields = AccidentalTool.Fields,
        })
        // Stem auto, up and down (Technique menu, Marks): the beats of the selected notes get a stem direction (a Guitar Pro save keeps it, probe RHY-015); the same line again, or Stem auto, goes back to automatic. A flipped stem and hidden stems are lost by the file and not built. One undo step each; no key.
        .Register(new EditorTool("stem-auto", "Stem auto", StemTool.Group,
            Key(EditorAction.StemAuto, EditorKeys.NoKey + EditorAction.StemAuto, false, false, "Let the page choose the stem direction of the selected notes again"),
            StemTool.RunAuto))
        .Register(new EditorTool("stem-up", "Stem up", StemTool.Group,
            Key(EditorAction.StemUp, EditorKeys.NoKey + EditorAction.StemUp, false, false, "Draw the stems of the selected notes up, or let the page choose again"),
            StemTool.RunUp))
        .Register(new EditorTool("stem-down", "Stem down", StemTool.Group,
            Key(EditorAction.StemDown, EditorKeys.NoKey + EditorAction.StemDown, false, false, "Draw the stems of the selected notes down, or let the page choose again"),
            StemTool.RunDown))
        // Break beam here and Reset beams (Technique menu, Marks): the beam after each selected note ends, the same line again joins it to the next note; Reset beams goes back to the time signature's beams. A Guitar Pro save keeps both exactly (probe RHY-012). Straight beams are not built: alphaTab has no field (probes RHY-018, LAY-030). One undo step each; no key.
        .Register(new EditorTool("beam-break", "Break beam here", BeamTool.Group,
            Key(EditorAction.BeamBreak, EditorKeys.NoKey + EditorAction.BeamBreak, false, false, "End the beam after the selected notes, or join it to the next note again"),
            BeamTool.RunBreakOrJoin)
        {
            HasMarkAlready = BeamTool.IsBrokenHere,
            LabelWhenMarked = "Join beam here",
        })
        .Register(new EditorTool("beam-reset", "Reset beams", BeamTool.Group,
            Key(EditorAction.BeamReset, EditorKeys.NoKey + EditorAction.BeamReset, false, false, "Beam the selected notes as the time signature says"),
            BeamTool.RunReset))
        // Make slashes and Back to notes (Bar menu): the selected beats are drawn as slashes and back; the notes stay and still play. A Guitar Pro save keeps the beat slash (probes TXT-028, NOT-026 part); slashes above or below the staff, slash rows, numbered notation and notehead schemes are lost by the file and not built. One undo step each; no key.
        .Register(new EditorTool("make-slashes", "Make slashes", SlashTool.Group,
            Key(EditorAction.MakeSlashes, EditorKeys.NoKey + EditorAction.MakeSlashes, false, false, "Draw the selected beats as slashes; the notes under them still play"),
            SlashTool.RunMake))
        .Register(new EditorTool("back-to-notes", "Back to notes", SlashTool.Group,
            Key(EditorAction.BackToNotes, EditorKeys.NoKey + EditorAction.BackToNotes, false, false, "Draw the selected slashes as notes again"),
            SlashTool.RunBack))
        // Clean up (Bar menu): the beams, stems and written spelling of the selected bars go back to what the page works out; notes, pitch and timing stay; one undo step; no key.
        .Register(new EditorTool("clean-up", "Clean up", CleanUpTool.Group,
            Key(EditorAction.CleanUp, EditorKeys.NoKey + EditorAction.CleanUp, false, false, "Reset the beams, stems and written sharps and flats of the selected bars"),
            CleanUpTool.Run)
        {
            Needs = ToolNeeds.Song,
        })
        // Other tuplet dialog (Note menu): the selected beats become a tuplet of any ratio the Guitar Pro writer keeps, 3 in 2 to 13 in 8 (probe RHY-007), typed as 5:3; a ratio that cannot be written keeps OK off with the reason. The look of the number and bracket is lost by the file (probe RHY-010) and not built. One undo step; no key.
        .Register(new EditorTool("other-tuplet", "Other tuplet", "Note length",
            Key(EditorAction.OtherTuplet, EditorKeys.NoKey + EditorAction.OtherTuplet, false, false, "Make the selected beats a tuplet of another ratio, such as 5 in the time of 3"),
            CustomTuplet.Run)
        {
            Fields = CustomTuplet.Fields,
        })
        // Whammy bar dialog (Technique menu): the beat of each selected note gets a dive, dip, rise, scoop or slack of a height from 3 tones down to 1 tone up over the whole beat, or a curve drawn on the graph (presets named as Guitar Pro 8's), or None to take it off. One undo step; no key.
        .Register(new EditorTool("whammy-bar", "Whammy bar", "Techniques",
            Key(EditorAction.WhammyBar, EditorKeys.NoKey + EditorAction.WhammyBar, false, false, "Give the beat of the selected notes a whammy bar dive, dip, rise, scoop or slack, or take it off"),
            WhammyTool.Run)
        {
            Fields = WhammyTool.Fields,
            StartWith = WhammyTool.StartWith,
        })
        // Harmonic (Technique menu): the selected notes get one harmonic kind (natural, artificial, pinch, tapped, semi, feedback) or none; the pitch is kept where another fret rings it; a note with no place for it is skipped and named. One undo step.
        .Register(new EditorTool("harmonic", "Harmonic", "Techniques",
            Key(EditorAction.Harmonic, EditorKeys.NoKey + EditorAction.Harmonic, false, false, "Choose the harmonic of the selected notes: natural, artificial, pinch, tapped, semi, feedback or none"),
            HarmonicTool.Run)
        {
            Fields = HarmonicTool.Fields,
        })
        // Song information: the text fields of the song (title, artist, ...) in one window, one undo step. Its line is in the File menu.
        .Register(new EditorTool("song-information", "Song information", SongInformationTool.Group,
            Key(EditorAction.SongInformation, EditorKeys.NoKey + EditorAction.SongInformation, false, false, "Edit the title, artist and the other text fields of the song"),
            SongInformationTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = SongInformationTool.Fields,
            StartWith = SongInformationTool.StartWith,
            ForgottenKeys = SongInformationTool.ForgottenKeys,
        })
        // Text: the free text of one beat (Guitar Pro's beat text; also the capo note on the first beat); an empty text deletes it. Its line is in the Note menu.
        .Register(new EditorTool("beat-text", "Text", BeatTextTool.Group,
            Key(EditorAction.BeatText, EditorKeys.NoKey + EditorAction.BeatText, false, false, "Write, change or delete the one-line text of the beat"),
            BeatTextTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = BeatTextTool.Fields,
            StartWith = BeatTextTool.StartWith,
            ForgottenKeys = BeatTextTool.ForgottenKeys,
        })
        // Chord name: a typed name (or one used in the song) above each selected beat with notes; Next goes on to the next beat with notes. Its line is in the Note menu.
        .Register(new EditorTool("chord-name", "Chord name", ChordNameTool.Group,
            Key(EditorAction.ChordName, EditorKeys.NoKey + EditorAction.ChordName, false, false, "Write, change or delete the chord name above the selected beats"),
            ChordNameTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = ChordNameTool.Fields,
            StartWith = ChordNameTool.StartWith,
            SongChoices = ChordNameTool.SongChoices,
            Preview = ChordNameTool.Preview,
            ForgottenKeys = ChordNameTool.ForgottenKeys,
            Continue = ChordNameTool.GoOn,
        })
        // Name from notes: no settings, so it runs at once; its line is in the Note menu.
        .Register(new EditorTool("name-from-notes", "Name from notes", ChordNameTool.Group,
            Key(EditorAction.NameFromNotes, EditorKeys.NoKey + EditorAction.NameFromNotes, false, false, "Write the chord name that fits the notes of the selected beats"),
            ChordNameTool.RunNameFromNotes)
        {
            Needs = ToolNeeds.Song,
        })
        // Chord box: a window with a grid of the track's strings and five frets (ChordBoxWindowState); the runner shows it. Its line is in the Note menu.
        .Register(new EditorTool(ChordBoxTool.Id, "Chord box", ChordBoxTool.Group,
            Key(EditorAction.ChordBox, EditorKeys.NoKey + EditorAction.ChordBox, false, false, "Draw the chord box of a beat: dots, open and muted strings, first fret and a barre"),
            (_, _) => EditResult.Refused("Choose Chord box… in the Note menu to open the window."))
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            OpensOwnWindow = true,
        })
        // Lyrics: the track's lyrics as one text from a bar on; OK writes it on the notes, Clear lyrics takes it off. Its line is in the Note menu.
        .Register(new EditorTool("lyrics", "Lyrics", LyricsTool.Group,
            Key(EditorAction.Lyrics, EditorKeys.NoKey + EditorAction.Lyrics, false, false, "Type the lyrics of the track as text; each syllable goes on the next note"),
            LyricsTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = LyricsTool.Fields,
            StartWith = LyricsTool.StartWith,
            PlaceKeys = [LyricsTool.BarKey],
            Following = LyricsTool.FollowFromBar,
            Preview = LyricsTool.Preview,
            ForgottenKeys = LyricsTool.ForgottenKeys,
        })
        // Duplicate section and Renumber markers: no settings, so they run at once. Their lines are in the Bar menu.
        .Register(new EditorTool("duplicate-section", "Duplicate section", BarTools.Group,
            Key(EditorAction.DuplicateSection, EditorKeys.NoKey + EditorAction.DuplicateSection, false, false, "Copy the section of the cursor's bar after itself, with the next free letter"),
            SectionDuplicateTool.DuplicateRun)
        {
            Needs = ToolNeeds.Song,
        })
        .Register(new EditorTool("renumber-markers", "Renumber markers", BarTools.Group,
            Key(EditorAction.RenumberMarkers, EditorKeys.NoKey + EditorAction.RenumberMarkers, false, false, "Put the letters of the section markers in order: A, B, C and on"),
            SectionDuplicateTool.RenumberRun)
        {
            Needs = ToolNeeds.Song,
        })
        // Add voice and Remove voice: up to four voices on a staff, on the selected bars. Add voice runs at once; Remove voice asks which voice. Their lines are in the Voice menu.
        .Register(new EditorTool("add-voice", "Add voice", BarTools.VoicesGroup,
            Key(EditorAction.AddVoice, EditorKeys.NoKey + EditorAction.AddVoice, false, false, "Add a voice of whole-bar rests to the selected bars (a staff has at most four voices)"),
            VoiceTool.AddRun)
        {
            Needs = ToolNeeds.Song,
        })
        .Register(new EditorTool("remove-voice", "Remove voice", BarTools.VoicesGroup,
            Key(EditorAction.RemoveVoice, EditorKeys.NoKey + EditorAction.RemoveVoice, false, false, "Take voice 2, 3 or 4 out of the selected bars"),
            VoiceTool.RemoveRun)
        {
            Needs = ToolNeeds.Song,
            Fields = VoiceTool.Fields,
        })
        // Delete empty rests: takes the voices 2 to 4 that hold only rests out of the selected bars (View > Hide empty rests only stops drawing them). Its line is in the Voice menu; no key.
        .Register(new EditorTool("delete-empty-rests", "Delete empty rests", BarTools.VoicesGroup,
            Key(EditorAction.DeleteEmptyRests, EditorKeys.NoKey + EditorAction.DeleteEmptyRests, false, false, "Take the voices 2 to 4 that hold only rests out of the selected bars"),
            VoiceTool.DeleteEmptyRestsRun)
        {
            Needs = ToolNeeds.Song,
        })
        // Move to voice 1 to 4 (an Edit submenu) and Copy voice to… (an Edit line): no keys. Copy voice to… asks which voices and bars, and Copy or Swap.
        .Register(MoveToVoiceTool(1, EditorAction.MoveToVoice1))
        .Register(MoveToVoiceTool(2, EditorAction.MoveToVoice2))
        .Register(MoveToVoiceTool(3, EditorAction.MoveToVoice3))
        .Register(MoveToVoiceTool(4, EditorAction.MoveToVoice4))
        .Register(new EditorTool("copy-voice", "Copy voice to", BarTools.VoicesGroup,
            Key(EditorAction.CopyVoice, EditorKeys.NoKey + EditorAction.CopyVoice, false, false, "Copy one voice over another, or swap two voices, on the selected bars or the whole song"),
            VoiceMoveTool.CopyRun)
        {
            Needs = ToolNeeds.Song,
            Fields = VoiceMoveTool.Fields,
            ForgottenKeys = VoiceMoveTool.ForgottenKeys,
            Preview = VoiceMoveTool.Preview,
        })
        // Join bars and Split bar: menu and Find a tool only, no key. Join bars needs music selected in two or more bars; Split bar cuts the cursor's bar in front of the cursor's beat.
        .Register(new EditorTool("join-bars", "Join bars", BarTools.Group,
            Key(EditorAction.JoinBars, EditorKeys.NoKey + EditorAction.JoinBars, false, false, "Make the selected bars one bar, with their time signatures added up"),
            BarTools.JoinRun))
        .Register(new EditorTool("split-bar", "Split bar", BarTools.Group,
            Key(EditorAction.SplitBar, EditorKeys.NoKey + EditorAction.SplitBar, false, false, "Cut the cursor's bar in two in front of the cursor's beat, in every track"),
            BarTools.SplitRun)
        {
            Needs = ToolNeeds.Song,
        })
        // Split into voices: the selected notes that overlap a later note go to another voice, by time (never on opening a file). Its line is in the Voice menu; no key. It sits with Remove overlapping notes in Note length (the Bars and repeats group is full).
        .Register(new EditorTool("split-into-voices", "Split into voices", NoteLength.Group,
            Key(EditorAction.SplitIntoVoices, EditorKeys.NoKey + EditorAction.SplitIntoVoices, false, false, "Put the selected notes that sound on over a later note in another voice"),
            (screen, _) => VoiceMoveTool.SplitRun(screen)))
        // Merge voices into chords: the notes of voices 2 to 4 that start and end with a beat of voice 1 join it (Voice menu, no key); the rest stay and the message names their bars.
        .Register(new EditorTool("merge-voices", "Merge voices into chords", NoteLength.Group,
            Key(EditorAction.MergeVoices, EditorKeys.NoKey + EditorAction.MergeVoices, false, false, "Join the notes of the other voices that sound together with a note of voice 1 into chords"),
            (screen, _) => TrackVoiceTools.MergeVoicesRun(screen)))
        // Merge tracks as voices… and Split into tracks…: whole-track changes with a window; Merge tracks as voices is in the Voice menu and Split into tracks in the Edit menu (the Track menu is full); no keys.
        .Register(new EditorTool("merge-tracks-as-voices", "Merge tracks as voices", TrackTools.Group,
            Key(EditorAction.MergeTracksAsVoices, EditorKeys.NoKey + EditorAction.MergeTracksAsVoices, false, false, "Make the other chosen tracks voices of the first chosen track"),
            TrackVoiceTools.MergeTracksRun)
        {
            Needs = ToolNeeds.Song,
            Fields = TrackVoiceTools.MergeFields,
            SongChoices = TrackVoiceTools.SongChoices,
            StartWith = TrackVoiceTools.StartWith,
            ForgottenKeys = TrackVoiceTools.ForgottenKeys,
        })
        .Register(new EditorTool("split-into-tracks", "Split into tracks", TrackTools.Group,
            Key(EditorAction.SplitIntoTracks, EditorKeys.NoKey + EditorAction.SplitIntoTracks, false, false, "Put the voices, or the notes of a chord from a pitch up, in new tracks"),
            TrackVoiceTools.SplitRun)
        {
            Needs = ToolNeeds.Song,
            Fields = TrackVoiceTools.SplitFields,
        })
        // Double staff…: a keyboard track gets one staff or two (piano style) split at one pitch; the sheets join the two staves with a brace. Its line is in the Tools menu only (the Track menu is full); no key.
        .Register(new EditorTool("double-staff", "Double staff", TrackTools.Group,
            Key(EditorAction.DoubleStaff, EditorKeys.NoKey + EditorAction.DoubleStaff, false, false, "Give a keyboard track one staff or two, split at a pitch"),
            StaffTools.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = StaffTools.Fields,
        })
        // Jump: the instruction (D.C., D.S. and their "al" forms) and the target sign of a bar, for every track. Its line is in the Bar menu.
        .Register(new EditorTool("jump", "Jump", BarTools.Group,
            Key(EditorAction.Jump, EditorKeys.NoKey + EditorAction.Jump, false, false, "Set or take away the jump instruction and the target sign of a bar"),
            JumpTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = JumpTool.Fields,
            StartWith = JumpTool.StartWith,
            Following = JumpTool.FollowBar,
            PlaceKeys = [JumpTool.BarKey],
            ForgottenKeys = JumpTool.ForgottenKeys,
        })
        // Track clef and Change clef at this bar: the clef a track starts with, and a clef change from a bar on (treble, treble 8vb or 8va, bass, alto, tenor); the sound never changes. Their lines are in the Bar menu (the Track menu is full); no keys.
        .Register(new EditorTool("track-clef", "Track clef", TrackTools.Group,
            Key(EditorAction.TrackClef, EditorKeys.NoKey + EditorAction.TrackClef, false, false, "Choose the clef the track starts with"),
            ClefTool.RunTrack)
        {
            Needs = ToolNeeds.Song,
            Fields = ClefTool.TrackFields,
            StartWith = ClefTool.StartWithTrack,
            ForgottenKeys = ClefTool.ForgottenKeys,
        })
        .Register(new EditorTool("change-clef", "Change clef", TrackTools.Group,
            Key(EditorAction.ChangeClef, EditorKeys.NoKey + EditorAction.ChangeClef, false, false, "Start another clef at a bar of the track, or take the change away with Same as before"),
            ClefTool.RunBar)
        {
            Needs = ToolNeeds.Song,
            Fields = ClefTool.BarFields,
            StartWith = ClefTool.StartWithBar,
            PlaceKeys = [ClefTool.BarKey],
            ForgottenKeys = ClefTool.ForgottenKeys,
        })
        // Tempo: the tempo of the cursor's bar, 20 to 400 beats per minute (a quarter note), or "Same as the bar before" to take it off (not on the first bar). The one tempo command of the score, the piano roll and the lists below. Its line is in the Bar menu and the right-click menu; its key (Ctrl+M) is the old Tempo key. One undo step.
        .Register(new EditorTool("tempo", "Tempo", TempoTool.Group,
            new EditorKey("M", true, false, EditorAction.Tempo, EditorKeys.BarGroup, "Set the tempo of the bar in beats per minute (BPM), or take it off with Same as the bar before"),
            TempoTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = TempoTool.Fields,
            StartWith = TempoTool.StartWith,
            ForgottenKeys = TempoTool.ForgottenKeys,
            Preview = TempoTool.Preview,
        })
        // Tempo ramp: one tempo for each bar from the cursor's bar, from a start tempo to an end tempo over 2 to 64 bars; rit. or accel. is written above the first bar (unless the beat has a text of the musician's own); the last bar gets the end tempo and nothing says "a tempo" after it. No key. One undo step.
        .Register(new EditorTool("tempo-ramp", "Tempo ramp", TempoTool.Group,
            Key(EditorAction.TempoRamp, EditorKeys.NoKey + EditorAction.TempoRamp, false, false, "Slow down or speed up gradually over 2 to 64 bars, one tempo for each bar"),
            TempoRampTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = TempoRampTool.Fields,
            StartWith = TempoRampTool.StartWith,
            ForgottenKeys = TempoRampTool.ForgottenKeys,
            Preview = TempoRampTool.Preview,
        })
        // Tempo changes: a window (TempoChangesWindowState, shown by the runner) that lists the first bar and every bar with a tempo of its own, with Change and Remove through the Tempo command; up to 400 rows. No key.
        .Register(new EditorTool(TempoChangesWindowState.ToolId, "Tempo changes", TempoTool.Group,
            Key(EditorAction.TempoChanges, EditorKeys.NoKey + EditorAction.TempoChanges, false, false, "List the tempo of the first bar and of every bar that changes it, to change or remove them"),
            (_, _) => EditResult.Refused("Choose Tempo changes… in the Tools menu to open the window."))
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            OpensOwnWindow = true,
        })
        // Pickup bar: the length of the first bar in sixteenths, 0 for none; the notes it cuts off are named in a question first. Its line is in the Bar menu; no key.
        .Register(new EditorTool("pickup-bar", "Pickup bar", SongInformationTool.Group,
            Key(EditorAction.PickupBar, EditorKeys.NoKey + EditorAction.PickupBar, false, false, "Make the first bar shorter than the time signature, or a full bar again"),
            PickupTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = PickupTool.Fields,
            StartWith = PickupTool.StartWith,
            ForgottenKeys = PickupTool.ForgottenKeys,
            QuestionAbout = PickupTool.Question,
            Check = PickupTool.Check,
            Preview = PickupTool.Preview,
            NoTrial = true,
        })
        // Barline: the line at the end of a bar, Normal or Double (a Guitar Pro file keeps no other style). Its line is in the Bar menu; no key.
        .Register(new EditorTool("barline", "Barline", SongInformationTool.Group,
            Key(EditorAction.Barline, EditorKeys.NoKey + EditorAction.Barline, false, false, "Make the line at the end of a bar a double barline, or a normal one again"),
            BarlineTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = BarlineTool.Fields,
            StartWith = BarlineTool.StartWith,
            PlaceKeys = [BarlineTool.BarKey],
            ForgottenKeys = BarlineTool.ForgottenKeys,
        })
        // Bar numbers: every bar, the first bar of each line, or never, for the sheet and the print. Its line is in the View menu; no key.
        .Register(new EditorTool("bar-numbers", "Bar numbers", SongInformationTool.Group,
            Key(EditorAction.BarNumbers, EditorKeys.NoKey + EditorAction.BarNumbers, false, false, "Show the bar numbers on every bar, on the first bar of each line, or not at all"),
            BarNumberTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = BarNumberTool.Fields,
            StartWith = BarNumberTool.StartWith,
            ForgottenKeys = BarNumberTool.ForgottenKeys,
        })
        // Bars per line: Auto or 1 to 8 bars on each line of the sheet and the print, for the whole song (a Guitar Pro file keeps no page size, margins, scale or indent). Its line is in the View menu; no key.
        .Register(new EditorTool("bars-per-line", "Bars per line", SongInformationTool.Group,
            Key(EditorAction.BarsPerLine, EditorKeys.NoKey + EditorAction.BarsPerLine, false, false, "Choose how many bars each line of the sheet and the print holds, or let the program decide"),
            BarsPerLineTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = BarsPerLineTool.Fields,
            StartWith = BarsPerLineTool.StartWith,
            ForgottenKeys = BarsPerLineTool.ForgottenKeys,
        })
        // Track names: full, short or none at the start of each line, and the tunings above the first line shown or hidden, for the whole song. Its line is in the View menu; no key.
        .Register(new EditorTool("track-names", "Track names", SongInformationTool.Group,
            Key(EditorAction.StaffNames, EditorKeys.NoKey + EditorAction.StaffNames, false, false, "Choose how the track names are written on the sheet and the print, and whether the tunings show"),
            StaffNamesTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = StaffNamesTool.Fields,
            StartWith = StaffNamesTool.StartWith,
            ForgottenKeys = StaffNamesTool.ForgottenKeys,
        })
        // Section: the marker of a bar (letter, name, Segno, Coda, Fine, Double Coda), for every track; also moves and deletes it. Its line is in the Bar menu.
        .Register(new EditorTool("section", "Section", BarTools.Group,
            Key(EditorAction.Section, EditorKeys.NoKey + EditorAction.Section, false, false, "Add, change, move or delete the section marker of a bar"),
            SectionTool.Run)
        {
            Needs = ToolNeeds.Song,
            Fields = SectionTool.Fields,
            StartWith = SectionTool.StartWith,
            PlaceKeys = [SectionTool.BarKey],
            ForgottenKeys = SectionTool.ForgottenKeys,
        })
        // Ghost note (FR-L02): the selected notes become Guitar Pro ghost notes (soft, in brackets), or lose the mark when every one has it; one undo step.
        .Register(new EditorTool("ghost-note", "Ghost note", TrackTools.Group,
            Key(EditorAction.GhostNote, "F1", true, true, "Mark the selected notes as ghost notes (in brackets), or take the mark away"),
            RollLaneTools.GhostNote)
        {
            Needs = ToolNeeds.Song,
            HasMarkAlready = RollLaneTools.HasGhostAlready,
        })
        // Copy lane values (FR-K19): copies the velocities of the selected notes. It changes no song, so it has no undo step.
        .RegisterRoll(new EditorTool(RollLaneTools.CopyId, "Copy lane values", RollNoteTools.EditGroup,
            RollNoKey(EditorAction.CopyLaneValues, "Copy the velocities of the selected notes"),
            RollLaneTools.CopyLaneValues)
        {
            Needs = ToolNeeds.Song,
            // Copying fills a clipboard that undo does not track, so a trial run never copies.
            NoTrial = true,
        })
        // Paste lane values (FR-K19): the copied velocities go in time order onto the selected notes; one undo step. Greyed out until something was copied. A Guitar Pro save rounds the exact velocities.
        .RegisterRoll(new EditorTool(RollLaneTools.PasteId, "Paste lane values", RollNoteTools.EditGroup,
            RollNoKey(EditorAction.PasteLaneValues, "Paste the copied velocities onto the selected notes, in time order"),
            RollLaneTools.PasteLaneValues)
        {
            Needs = ToolNeeds.Song,
        })
        // Colour notes by (FR-K24, FR-Q02): what decides the colour of the notes in the roll (velocity, pitch, string, pitch bend). A view setting; no undo step.
        .RegisterRoll(new EditorTool("note-colour-by", "Colour notes by", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.NoteColourBy, "Colour the notes by velocity, pitch, string or pitch bend"),
            RollViewTools.SetNoteColourMode)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            Fields = RollViewTools.ColourByFields,
            StartWith = RollViewTools.StartColourBy,
        })
        // Lane shows (FR-K06): the lane under the notes shows the velocities, or the written dynamics (ppp to fff) of every beat. A view setting; no undo step.
        .RegisterRoll(new EditorTool("lane-shows", "Lane shows", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.LaneShows, "Show the velocities or the written dynamics in the lane under the notes"),
            RollViewTools.SetLaneKind)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            Fields = RollViewTools.LaneShowsFields,
            StartWith = RollViewTools.StartLaneShows,
        })
        // The ruler's song-structure tools (RollBarTools, FR-S17 to S19), also the lines of the ruler's right-click menu: each is the Editor's own bar command for every track, one undo step.
        .Register(new EditorTool("time-signature-from-bar", "Bar time signature", BarTools.Group,
            RollNoKey(EditorAction.TimeSignatureFromBar, "Set a time signature from a bar on, until the next change"),
            RollBarTools.SetTimeSignature)
        {
            Needs = ToolNeeds.Song,
            Fields = RollBarTools.TimeSignatureFields,
            ForgottenKeys = RollBarTools.ForgottenKeys,
            StartWith = RollBarTools.StartWith,
            PlaceKeys = [RollBarTools.BarKey],
        })
        .Register(new EditorTool("key-signature-from-bar", "Bar key signature", BarTools.Group,
            RollNoKey(EditorAction.KeySignatureFromBar, "Set a key signature from a bar on, until the next change"),
            RollBarTools.SetKeySignature)
        {
            Needs = ToolNeeds.Song,
            Fields = RollBarTools.KeySignatureFields,
            ForgottenKeys = RollBarTools.ForgottenKeys,
            StartWith = RollBarTools.StartWith,
            PlaceKeys = [RollBarTools.BarKey],
        })
        .Register(new EditorTool("insert-bars-from-ruler", "Insert bars", BarTools.Group,
            RollNoKey(EditorAction.InsertBarsFromRuler, "Put empty bars in every track before a bar"),
            RollBarTools.InsertBars)
        {
            Needs = ToolNeeds.Song,
            Fields = RollBarTools.InsertFields,
            ForgottenKeys = RollBarTools.ForgottenKeys,
            StartWith = RollBarTools.StartWith,
            PlaceKeys = [RollBarTools.BarKey],
            Preview = RollBarTools.PreviewInsert,
        })
        .Register(new EditorTool("delete-bars-from-ruler", "Delete bars", BarTools.Group,
            RollNoKey(EditorAction.DeleteBarsFromRuler, "Take bars out of every track"),
            RollBarTools.DeleteBars)
        {
            Needs = ToolNeeds.Song,
            Fields = RollBarTools.DeleteFields,
            ForgottenKeys = RollBarTools.DeleteForgottenKeys,
            StartWith = RollBarTools.StartDeleteWith,
            PlaceKeys = [RollBarTools.BarKey],
            Preview = RollBarTools.PreviewDelete,
        })
        // Piano roll help (FR-P11): a searchable list of the roll's keys and mouse gestures. Opens a list only; no song change, no undo step.
        .RegisterRoll(new EditorTool("roll-help", "Piano roll help", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.RollHelp, "Search the keys and mouse gestures of the piano roll"),
            RollViewTools.ShowHelp)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        // Open in roll (FR-T15): the file dialog, then the song shows in the roll alone. The Files panel's right-click menu has the same line.
        .RegisterRoll(new EditorTool("open-song-in-roll", "Open in piano roll", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.OpenSongInRoll, "Pick a song file and show it in the piano roll"),
            RollViewTools.OpenSongInRoll)
        {
            Needs = ToolNeeds.Nothing,
            NoTrial = true,
        })
        // Stamp: hear before placing (FR-B21): plays the chord the Stamp would place where the mouse is in the roll. No song change, no undo step.
        .RegisterRoll(new EditorTool("hear-stamp-chord", "Hear stamp chord", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.HearStampChord, "Play the chord the Stamp would place under the mouse, before you place it"),
            RollViewTools.HearStampChord)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
        })
        // Arpeggio side button (FR-J06): the selected chords become arpeggios at once with the settings Chord to arpeggio last had; its dialog is the Tools menu's Chord to arpeggio.
        .Register(new EditorTool("arpeggio-last", "Arpeggiate a chord", ArpeggioTool.Group,
            RollNoKey(EditorAction.ArpeggioLast, "Turn the selected chords into arpeggios with the last Chord to arpeggio settings"),
            ArpeggioTool.Run)
        {
            SettingsFromTool = "arpeggio",
        })
        // Side buttons (FR-B27): which one-click buttons the strip at the roll's right edge shows; a check box per offered button. A view setting; no undo step.
        .RegisterRoll(new EditorTool("side-tool-bar-buttons", "Side buttons", RollViewTools.ViewGroup,
            RollNoKey(EditorAction.SideBarButtons, "Choose the buttons on the side tool bar of the roll"),
            RollViewTools.SetSideBarButtons)
        {
            Needs = ToolNeeds.Song,
            NoTrial = true,
            Fields = PianoRoll.RollSideBar.Fields,
        });
}
