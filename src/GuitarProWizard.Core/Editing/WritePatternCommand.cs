using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Writes a generated note pattern over whole bars through the Pattern library's insert (<see cref="InsertPatternCommand"/>), as one undo step: into the bars of
/// the track the pattern was made for (their music is replaced, the rest of the song stays), or into a new track of the same bars that the command adds
/// first (a guitar or bass track with the source track's sound; it has the same bar lines and whole-bar rests outside the pattern). A drum pattern gets a new drum
/// track. The message names what the insert had to leave out or shorten.
/// </summary>
public sealed class WritePatternCommand(string name, PatternNotes notes, BeatPosition start, bool newTrack, IReadOnlyList<SelectedItem>? replaced = null) : IEditCommand
{
    internal const string NoNotes = "The settings give no notes in these bars, so nothing was changed.";

    private const int BassStringCount = 4;
    private const int SteelGuitarProgram = 25;
    private const int ElectricBassProgram = 33;

    private AddTrackCommand? addTrack;
    private InsertPatternCommand? insert;
    private DeleteSelectionCommand? clear;

    public string Description => $"Generate {name}";

    public EditResult Apply(Score score)
    {
        addTrack = null;
        insert = null;
        clear = null;
        // A pattern of rests alone would only take the music of the bars away.
        if (notes.Steps.Count == 0)
        {
            return EditResult.Refused(NoNotes);
        }

        var source = Selection.Find(score, start);
        if (source is null)
        {
            return EditResult.Refused("Select the bars the pattern goes into.");
        }

        var target = start;
        if (newTrack)
        {
            var staff = source.Voice.Bar.Staff;
            var (family, program) = SoundFor(staff);
            // The pitches were chosen for the source staff's strings, so the new track is tuned like it (a drum track has none).
            addTrack = new AddTrackCommand(family, program, name, staff.IsPercussion ? null : Tunings.LowToHigh(staff));
            var added = addTrack.Apply(score);
            if (!added.Success)
            {
                addTrack = null;
                return added;
            }

            // The capo is kept apart from the strings, so it is passed on with them.
            if (!staff.IsPercussion)
            {
                DuplicateTrackCommand.CopyStrings(staff, score.Tracks[^1].Staves[0]);
            }

            target = new BeatPosition(score.Tracks.Count - 1, 0, start.Bar, 0, 0);
        }

        // Selected music of other voices in these bars is replaced too: it becomes rests first, as Delete makes them.
        if (!newTrack && replaced is { Count: > 0 })
        {
            clear = new DeleteSelectionCommand(replaced);
            var cleared = clear.Apply(score);
            if (!cleared.Success)
            {
                clear = null;
                return cleared;
            }
        }

        var pattern = new LibraryPattern(name, "", PatternKinds.Notes, new Dictionary<string, string>(), notes);
        insert = new InsertPatternCommand(pattern, [new SelectedItem(target, null)], null);
        var result = insert.Apply(score);
        if (!result.Success)
        {
            insert = null;
            clear?.Undo(score);
            clear = null;
            addTrack?.Undo(score);
            addTrack = null;
        }

        return result;
    }

    /// <summary>The source track's own sound when it is a guitar or a bass, else a steel guitar (or an electric bass for four strings or fewer).</summary>
    private static (InstrumentFamily Family, int Program) SoundFor(Staff staff)
    {
        if (staff.IsPercussion)
        {
            return (InstrumentFamily.Drums, 0);
        }

        int program = (int)staff.Track.PlaybackInfo.Program;
        var family = InstrumentFamilies.OfProgram(program);
        if (family is InstrumentFamily.Guitars or InstrumentFamily.Bass)
        {
            return (family, program);
        }

        return staff.Tuning.Count <= BassStringCount ? (InstrumentFamily.Bass, ElectricBassProgram) : (InstrumentFamily.Guitars, SteelGuitarProgram);
    }

    public void Undo(Score score)
    {
        insert?.Undo(score);
        clear?.Undo(score);
        addTrack?.Undo(score);
    }
}
