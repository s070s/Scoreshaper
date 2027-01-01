using System.IO;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Playing notes into the roll: the computer keyboard as a piano with its octave keys, velocity and chords, entering the played notes at the cursor, and MIDI
/// files dropped on the roll or merged into the track (FR-N01 to N03, N21, N22, N29, N30). The rules are in <see cref="RollComputerKeyboard"/>,
/// <see cref="RollStepEntry"/> and <see cref="RollMidiImport"/>; this part plays the keys, hands each edit to the Editor and says what happened.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const string MergeTitle = "Choose a MIDI file to merge into the track";
    private const string KeyboardPianoOnNotice = "Keyboard piano is on: click the roll, then play Z to M and Q to U. Minus and Equals move the octave.";

    private readonly RollComputerKeyboard computerKeyboard = new();
    private readonly RollStepEntry stepEntry = new();
    private bool isKeyboardPiano;
    private bool isKeyboardVelocityLoaded;

    /// <summary>Reset all settings: the next letter key takes the loudness of the velocity tool again.</summary>
    public void ForgetKeyboardVelocity() => isKeyboardVelocityLoaded = false;

    /// <summary>True while the letter keys of the roll play notes (the roll's own letter keys then wait).</summary>
    public bool IsKeyboardPiano => isKeyboardPiano;

    /// <summary>
    /// Whether played keys enter notes: the one switch of the roll's Keyboard entry and the Note menu's MIDI keyboard line of the score. It is remembered in the
    /// Editor's settings, so it is there at the next start.
    /// </summary>
    private bool EntersKeyboardNotes
    {
        get => editorSettings().MidiKeyboardEntry;
        set
        {
            if (editorSettings().MidiKeyboardEntry == value)
            {
                return;
            }

            editorSettings().MidiKeyboardEntry = value;
            saveSettings();
        }
    }

    /// <summary>
    /// A key went down in the roll. True when the keyboard is a piano and the key is one of its keys (the key is used, a held key's repeat too), so the roll's
    /// own key of that letter does not run. The note is heard at once; a note is entered when the keys are up (<see cref="PianoKeyUp"/>).
    /// </summary>
    public bool PianoKeyDown(string keyName)
    {
        var letterKey = Model is null ? RollLetterKey.NotUsed : RollLetterKeys.Of(LetterKeySwitches(), keyName);
        if (letterKey == RollLetterKey.NotUsed)
        {
            return false;
        }

        if (letterKey == RollLetterKey.MidiRest)
        {
            EnterMidiRest();
            return true;
        }

        if (!isKeyboardVelocityLoaded)
        {
            // The window of the velocity tool keeps its number between runs of the app; the keys start at that number, not at 100.
            computerKeyboard.SetVelocity(host.KeyboardVelocity);
            isKeyboardVelocityLoaded = true;
        }

        if (computerKeyboard.KeyDown(keyName) is { } pitch)
        {
            // The live voice of the MIDI keyboard: heard also while the song plays, whatever "Hear notes while entering them" says.
            MidiInputHub.PlayLive(MidiInputEvent.NoteOn(pitch, computerKeyboard.Velocity, MidiInputHub.NowMilliseconds));
            ShowHeldChord();
        }

        return true;
    }

    /// <summary>A piano key went up. With entering on, the keys of a finished chord become notes at the cursor, one undo step (FR-N03, N30).</summary>
    public void PianoKeyUp(string keyName)
    {
        if (computerKeyboard.HeldPitchOf(keyName) is { } pitch)
        {
            MidiInputHub.PlayLive(MidiInputEvent.NoteOff(pitch, MidiInputHub.NowMilliseconds));
        }

        var chord = computerKeyboard.KeyUp(keyName);
        ShowHeldChord();
        if (chord is null || !EntersKeyboardNotes)
        {
            return;
        }

        EnterChord(chord, RollKeySource.ComputerKeyboard);
    }

    /// <summary>The keyboard left the roll: keys held down are forgotten, so none stays down and no half chord is entered.</summary>
    public void ReleaseKeyboard()
    {
        LetGoOfHeldPianoKeys();
        computerKeyboard.ReleaseAll();
        ShowHeldChord();
    }

    /// <summary>Ends the sound of every piano key still held, so no note rings on after the keyboard left the roll.</summary>
    private void LetGoOfHeldPianoKeys()
    {
        foreach (int pitch in computerKeyboard.HeldPitches.ToList())
        {
            MidiInputHub.PlayLive(MidiInputEvent.NoteOff(pitch, MidiInputHub.NowMilliseconds));
        }
    }

    /// <summary>Minus or Equals while the keyboard is a piano: the octave moves (FR-N02). False when it is not, so the Editor's own key runs.</summary>
    private bool ShiftKeyboardOctave(int direction)
    {
        if (!isKeyboardPiano)
        {
            return false;
        }

        bool moved = computerKeyboard.ShiftOctave(direction);
        int lowest = computerKeyboard.LowestPitch;
        string range = $"{NoteNames.ToName(lowest)} to {NoteNames.ToName(lowest + RollComputerKeyboard.KeyCount - 1)}";
        if (moved)
        {
            host.ShowNotice($"Keyboard piano: {range}.");
            return true;
        }

        host.ShowMessage($"The keyboard piano cannot go any {(direction < 0 ? "lower" : "higher")} ({range}).");
        return true;
    }

    /// <summary>The Chord library writes a chord here: the pitches are entered as one chord at the play line, as a chord played on the computer keyboard is.</summary>
    public EditResult EnterChordAtPlayLine(IReadOnlyList<int> chord) => EnterChord(chord, RollKeySource.ChordLibrary);

    private EditResult EnterChord(IReadOnlyList<int> chord, RollKeySource source) =>
        EnterKeys([.. chord.Select(pitch => new PlayedKey(pitch, computerKeyboard.Velocity))], source);

    /// <summary>Enters the keys as one chord at the step place, one undo step: the end of both the computer keyboard's chord and the MIDI keyboard's (FR-N03, N05).</summary>
    private EditResult EnterKeys(IReadOnlyList<PlayedKey> keys, RollKeySource source)
    {
        if (Model is null || screen is null)
        {
            return EditResult.Done([]);
        }

        var context = KeyContext();
        long tick = stepEntry.TickFor(CursorTick());
        var edit = RollStepEntry.EnterChord(Model, context, tick, keys, source, screen.Score.Tracks[ModelTrack].Staves[StaffIndex]);
        if (edit.Command is not { } command)
        {
            host.ShowMessage(edit.Message);
            return EditResult.Refused(edit.Message);
        }

        if (!ApplyToEditor(command))
        {
            return EditResult.Refused(host.RollEditSentence);
        }

        if (command.Placed.Count == 0)
        {
            return EditResult.Done([]);
        }

        // The cursor goes to the next step, so the score shows where the next chord lands; the roll keeps the exact place itself when the cursor cannot stand there.
        long nextTick = RollStepEntry.TickAfterRest(Model!.Time, tick, context);
        MovePlayTo(nextTick);
        stepEntry.Entered(CursorTick(), nextTick);
        host.SayEnteredNotes(command.Placed);
        if (edit.Area is { } area)
        {
            RollFollow.Reveal(View, area);
            Repaint();
        }

        return EditResult.Done([]);
    }

    // ----- The tools (IRollViewHost) -----

    EditResult IRollViewHost.ToggleComputerKeyboard()
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return EditResult.Refused(refusal);
        }

        isKeyboardPiano = !isKeyboardPiano;

        ResetKeyboardInput();
        return EditResult.DoneSaying(isKeyboardPiano ? KeyboardPianoOnNotice : "Keyboard piano is off.");
    }

    EditResult IRollViewHost.ToggleKeyboardEntry()
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return EditResult.Refused(refusal);
        }

        EntersKeyboardNotes = !EntersKeyboardNotes;
        ResetKeyboardInput();
        return EditResult.DoneSaying(EntersKeyboardNotes
            ? KeySentences.MidiEntryOnFor(isRollShown: true, MidiInputHub.WhyNoKeyboard(), letterKeysPlay: isKeyboardPiano)
            : "Played keys no longer enter notes.");
    }

    EditResult IRollViewHost.SetKeyboardVelocity(int velocity)
    {
        computerKeyboard.SetVelocity(velocity);
        isKeyboardVelocityLoaded = true;
        return EditResult.DoneSaying($"Computer keyboard velocity: {computerKeyboard.Velocity}.");
    }

    EditResult IRollViewHost.MergeMidiFile()
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return EditResult.Refused(refusal);
        }

        string? path = Dialogs.PickMidiFile(MergeTitle);
        return path is null ? EditResult.Done([]) : AddMidiFile(path, dropTick: null);
    }

    private void ResetKeyboardInput()
    {
        LetGoOfHeldPianoKeys();
        computerKeyboard.ReleaseAll();
        stepEntry.Reset();
        midiEntry.Reset();
        chordTimer.Stop();
    }

    // ----- MIDI files -----

    /// <summary>
    /// A .mid file was dropped on the roll at the point (x, y) (FR-N21): the tick its first note goes to, the one under the point (on the grid when
    /// the roll snaps). Null for another kind of file, which is left to the Editor and opens as a song.
    /// </summary>
    public long? MidiDropTick(string path, double x, double y)
    {
        if (Model is null || screen is null || !RollMidiImport.HasMidiEnding(path))
        {
            return null;
        }

        long tick = Math.Max(0, RollHitTest.At(Model, View, x, y).Tick);
        if (SnapsToGrid && Model.Time.BarCount > 0)
        {
            tick = RollGrid.Snap(Model.Time, tick, GridStep.ExactTicks, allowsPastEnd: true);
        }

        return tick;
    }

    /// <summary>Adds the notes of the dropped file at the tick <see cref="MidiDropTick"/> gave.</summary>
    public void AddDroppedMidi(string path, long tick, string moreSentence)
    {
        var result = AddMidiFile(path, tick);
        // Of several dropped files only the first is taken, and the same line says so.
        result = result with { Message = $"{result.Message} {moreSentence}".Trim() };
        if (!result.Success)
        {
            host.ShowMessage(result.Message);
        }
        else if (result.Message.Length > 0)
        {
            host.ShowNotice(result.Message);
        }
    }

    /// <summary>Reads the file and adds its notes: at the drop tick, or at their own time when it is a merge (null).</summary>
    private EditResult AddMidiFile(string path, long? dropTick)
    {
        var read = RollMidiImport.Read(path);
        if (read.Song is not { } song || Model is null)
        {
            return EditResult.Refused(read.Problem.Length > 0 ? read.Problem : NoRollShown);
        }

        var edit = dropTick is { } tick
            ? RollMidiImport.Drop(Model, KeyContext(), song, tick)
            : RollMidiImport.Merge(Model, KeyContext(), song, screen!.Score);
        if (edit.Command is not { } command)
        {
            return EditResult.Refused(edit.Message);
        }

        bool isDone = ApplyToEditor(command);
        if (isDone && command.Placed.Count > 0 && edit.Area is { } area)
        {
            RollFollow.Reveal(View, area);
            Repaint();
        }

        // Handed back, not shown here: the menu line shows the result it gets, over anything written before.
        // A merge into a song with repeats says how it read the file, before what the reading warned about.
        string about = RollEditorKeys.JoinedMessage(edit.Message, read.Warning);
        return RollMidiImport.AddedResult(isDone, host.RollEditSentence, command.Placed.Count, path, about);
    }

    // ----- Menu -----

    /// <summary>The roll's menu lines for the computer keyboard (FR-N01, N03, N29), for merging a MIDI file (FR-N22) and for exporting the selection as MIDI (FR-O03).</summary>
    private void AddKeyboardLines(List<RollMenuLine> lines)
    {
        List<RollMenuLine> keyboard =
        [
            new("Keyboard piano", IsChecked: isKeyboardPiano, Run: () => RunKeyTool(((IRollViewHost)this).ToggleComputerKeyboard)),
            new("Keyboard entry", IsChecked: EntersKeyboardNotes, Run: () => RunKeyTool(((IRollViewHost)this).ToggleKeyboardEntry)),
            new("Octave down", EditorKeys.ShortcutOf(EditorAction.RollOctaveDown), Run: () => ShiftKeyboardOctave(-1), IsEnabled: isKeyboardPiano),
            new("Octave up", EditorKeys.ShortcutOf(EditorAction.RollOctaveUp), Run: () => ShiftKeyboardOctave(1), IsEnabled: isKeyboardPiano),
            ToolLine("Computer keyboard velocity…", EditorAction.ComputerKeyboardVelocity),
        ];
        lines.Add(new RollMenuLine("Computer keyboard", Children: keyboard));
        lines.Add(ToolLine("Merge MIDI…", EditorAction.MergeMidi));
        lines.Add(ToolLine("Export selection MIDI…", EditorAction.ExportSelectionMidi));
    }
}
