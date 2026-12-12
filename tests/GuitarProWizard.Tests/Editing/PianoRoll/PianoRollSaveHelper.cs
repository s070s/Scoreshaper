using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>One roll note reduced to what a save must keep: where it starts and sounds, its length and its pitch and velocity.</summary>
public sealed record RollFact(long Start, long WrittenStart, int WrittenTicks, int SoundTicks, int Pitch, int Velocity);

/// <summary>One note of a MIDI file: tick, pitch, length in ticks and velocity.</summary>
public sealed record MidiFact(long Time, int Pitch, long Length, int Velocity);

/// <summary>
/// What the save-and-reopen proofs of the roll's edits share (SS-PR-S1-23): a song open in an Editor screen with a temporary folder, saves as .gp and .mid
/// through the real <see cref="SongSaver"/>, and the note lists that are compared note by note.
/// </summary>
public sealed class RollSaveRig : IDisposable
{
    /// <summary>The start of the one rounding warning (<c>NotePerformanceRounding</c>); a save says it once, however many notes were rounded.</summary>
    public const string RoundingWarningStart = "Guitar Pro cannot hold the exact MIDI values, so they were rounded: ";

    private const int PppVelocity = 15;
    private const int VelocityStep = 16;
    private const int DynamicsCount = 8;
    private const string Header = "\\title \"T\" . ";

    private readonly TempFolder folder = new("rollsave");

    public RollSaveRig(string alphaTex)
    {
        Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Header + alphaTex), "", SongPlace.New, [], []));
    }

    public EditorScreen Screen { get; }

    public Score Score => Screen.Score;

    public string FolderPath => folder.Path;

    public void Dispose() => folder.Dispose();

    /// <summary>The roll's notes of the first staff of the track, as the roll reads them now.</summary>
    public RollModel Model(int track = 0) => RollModel.Build(Score, track, 0);

    /// <summary>The Recycle Bin is faked (nothing is replaced in these tests); the Demo flag is the test's choice.</summary>
    public static SongSaver Saver(bool isDemo = false) => new(_ => "", _ => true, null, isDemo);

    /// <summary>Applies the command through the screen (one undo step) and checks it was done.</summary>
    public EditResult Apply(IEditCommand command)
    {
        var result = Screen.Apply(command);
        Assert.True(result.Success, result.Message);
        return result;
    }

    /// <summary>Saves the song as a file of the folder; "" when saved, else the sentence. <paramref name="warning"/> is the rounding warning of a .gp save.</summary>
    public string Save(string fileName, out string warning) => Saver().Save(Score, Path.Combine(folder.Path, fileName), null, out warning);

    /// <summary>Opens a saved file the way the Editor opens a song.</summary>
    public EditorSong Open(string fileName)
    {
        var opened = EditorSongs.Open(Path.Combine(folder.Path, fileName), "", "");
        Assert.True(opened.Song is not null, opened.Message);
        return opened.Song!;
    }

    /// <summary>Gives the note (counted in the roll's time order) these exact values, without an undo step: the song as it was opened.</summary>
    public void SetValues(int noteNumber, NotePerformance values)
    {
        var note = RollKeyEdits.EditedNotes(Model())[noteNumber];
        var position = note.Position;
        var beat = Score.Tracks[position.Track].Staves[position.Staff].Bars[position.Bar].Voices[position.Voice].Beats[position.Beat];
        NotePerformances.Set(beat.Notes.First(candidate => (int)candidate.String == note.NoteKey), values);
    }

    /// <summary>True when any note of the song has exact MIDI values.</summary>
    public bool HasExactValues() => HasExactValues(Score);

    public static bool HasExactValues(Score score) => Core.Building.ScoreFacts.AllNotes(score).Any(NotePerformances.Has);

    /// <summary>The notes of the edited voice in time order (start, pitch), what a save must keep note by note.</summary>
    public static List<RollFact> Facts(RollModel model) =>
        [.. RollKeyEdits.EditedNotes(model).Select(note => new RollFact(note.Start, note.WrittenStart, note.WrittenTicks, note.SoundTicks, note.Pitch, note.Velocity))
            .OrderBy(fact => fact.Start).ThenBy(fact => fact.Pitch)];

    /// <summary>The notes of the first track of MIDI bytes in time order (keyswitch notes are not left out: the cases here have none).</summary>
    public static List<MidiFact> MidiNotes(byte[] midi) =>
        [.. MidiFile.Read(new MemoryStream(midi)).GetNotes()
            .Select(note => new MidiFact(note.Time, note.NoteNumber, note.Length, note.Velocity))
            .OrderBy(fact => fact.Time).ThenBy(fact => fact.Pitch)];

    /// <summary>The velocity a dynamic gives (ppp 15, pp 31, ... fff 127): what a .gp save turns an exact velocity into.</summary>
    public static int DynamicVelocity(int exactVelocity) =>
        PppVelocity + (VelocityStep * Math.Clamp((int)Math.Round((exactVelocity - PppVelocity) / (double)VelocityStep), 0, DynamicsCount - 1));

    /// <summary>How many times the sentence is in the text.</summary>
    public static int Count(string text, string sentence)
    {
        int count = 0;
        for (int at = text.IndexOf(sentence, StringComparison.Ordinal); at >= 0; at = text.IndexOf(sentence, at + sentence.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
