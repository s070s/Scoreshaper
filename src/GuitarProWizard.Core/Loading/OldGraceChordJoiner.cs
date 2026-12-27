using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A .gp3, .gp4 or .gp5 file gives a beat at most one grace note on each string, all at one place in time, but alphaTab makes a grace beat of its own
/// of every one, so the grace notes of a chord were played one after the other. All grace notes of one kind before a main beat become one beat.
/// </summary>
internal static class OldGraceChordJoiner
{
    public static void Join(Score score)
    {
        var voices = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices);
        var emptied = voices.SelectMany(JoinVoice).ToList();
        if (emptied.Count == 0)
        {
            return;
        }

        var bars = emptied.Select(beat => beat.Voice.Bar).Distinct().ToList();
        // Takes the emptied beats out and numbers the others again; finishing the bars builds the grace groups anew.
        EmptyGraceBeats.Drop(emptied);
        BarRules.Finish(bars);
    }

    /// <summary>Moves the notes together; returns the grace beats that have none left.</summary>
    private static List<Beat> JoinVoice(Voice voice)
    {
        var emptied = new List<Beat>();
        var graces = new List<Beat>();
        foreach (var beat in voice.Beats)
        {
            if (beat.GraceType != GraceType.None)
            {
                graces.Add(beat);
                continue;
            }

            // A grace note before the beat and one on the beat stay two beats.
            foreach (var kind in graces.GroupBy(grace => grace.GraceType))
            {
                emptied.AddRange(JoinInto(kind.First(), kind.Skip(1).ToList()));
            }

            graces.Clear();
        }

        return emptied;
    }

    /// <summary>The joined beat keeps the loudness of the first note.</summary>
    private static List<Beat> JoinInto(Beat first, List<Beat> others)
    {
        foreach (var other in others)
        {
            foreach (var note in other.Notes.ToList())
            {
                other.RemoveNote(note);
                note.Dynamics = first.Dynamics;
                first.AddNote(note);
            }
        }

        NoteCommand.NumberNotes(first);
        return others;
    }
}
