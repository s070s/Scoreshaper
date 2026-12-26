using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Keeps the text, chord name and lyrics of the rests that a command may use up: they stand at a place in the bar. <see cref="Take"/> before the beats
/// change, <see cref="Place"/> after the bars are finished, <see cref="Undo"/> before the beats go back.
/// </summary>
internal sealed class HeldRestMarks
{
    private const double SameTime = 1;

    private sealed record Held(Beat Rest, Voice Voice, double Start, IReadOnlyList<Beat> Later);

    private readonly List<Held> held = [];
    private readonly List<(Beat Beat, string? Text, string? ChordId, IList<string>? Lyrics)> changed = [];

    /// <param name="voices">The voices that may lose a rest, the bars of each in song order.</param>
    public static HeldRestMarks Take(IReadOnlyList<Voice> voices)
    {
        var marks = new HeldRestMarks();
        foreach (var voice in voices)
        {
            foreach (var rest in voice.Beats.Where(HasMarks))
            {
                marks.held.Add(new Held(rest, voice, rest.DisplayStart, LaterBeats(voices, voice, rest)));
            }
        }

        return marks;
    }

    /// <summary>A rest (or empty space) with a text, a chord name or lyrics.</summary>
    public static bool HasMarks(Beat beat) =>
        beat.Notes.Count == 0 && (!string.IsNullOrEmpty(beat.Text) || !string.IsNullOrEmpty(beat.ChordId) || WordsOf(beat.Lyrics).Length > 0);

    /// <summary>
    /// Gives the marks of every rest that is gone to the beat that starts at its place, else to the longer beat that took its time. Returns what
    /// the message has to say.
    /// </summary>
    /// <param name="closesGaps">The music after a rest moves up to it, so the beat that followed the rest gets its marks, and the message says so.</param>
    public List<string> Place(bool closesGaps = false)
    {
        var said = new List<string>();
        foreach (var entry in held.Where(entry => !entry.Rest.Voice.Beats.Contains(entry.Rest)))
        {
            var beats = entry.Voice.Beats.Where(beat => beat.GraceType == GraceType.None).ToList();
            var follower = closesGaps ? entry.Later.FirstOrDefault(beat => beat.Voice.Beats.Contains(beat)) : null;
            var starting = beats.FirstOrDefault(beat => Math.Abs(beat.DisplayStart - entry.Start) <= SameTime);
            var heir = follower ?? starting ?? beats.LastOrDefault(beat => beat.DisplayStart < entry.Start);
            if (heir is null)
            {
                continue;
            }

            string place = follower is not null ? "the following beat" : starting is not null ? "" : LongerOne(heir);
            said.AddRange(HandTo(entry.Rest, heir, place));
        }

        return said;
    }

    public void Undo()
    {
        foreach (var (beat, text, chordId, lyrics) in Enumerable.Reverse(changed))
        {
            beat.Text = text;
            beat.ChordId = chordId;
            beat.Lyrics = lyrics;
        }

        changed.Clear();
    }

    private static List<Beat> LaterBeats(IReadOnlyList<Voice> voices, Voice voice, Beat rest)
    {
        var sameLine = voices.SkipWhile(other => other != voice).Where(other => other.Bar.Staff == voice.Bar.Staff && other.Index == voice.Index);
        return sameLine.SelectMany(other => other.Beats).SkipWhile(beat => beat != rest).Skip(1).ToList();
    }

    private static string LongerOne(Beat heir) => heir.Notes.Count > 0 ? "the longer note" : "the longer rest";

    /// <param name="place">Where the marks stand now, for the message; "" when they keep their place, which needs no word.</param>
    private List<string> HandTo(Beat rest, Beat heir, string place)
    {
        var (text, chordId, lyrics) = (heir.Text, heir.ChordId, heir.Lyrics);
        changed.Add((heir, text, chordId, lyrics));
        var said = RemovedBeatMarks.HandOver(rest, heir, "the rest", withSounds: false);
        if (place.Length == 0)
        {
            return said;
        }

        if (heir.Text != text)
        {
            said.Add($"The text \"{heir.Text}\" now stands on {place}.");
        }

        if (heir.ChordId != chordId)
        {
            said.Add($"The chord name \"{heir.Chord?.Name}\" now stands on {place}.");
        }

        if (!ReferenceEquals(heir.Lyrics, lyrics))
        {
            said.Add($"The lyrics \"{WordsOf(heir.Lyrics)}\" now stand on {place}.");
        }

        return said;
    }

    private static string WordsOf(IList<string>? lyrics) => string.Join(" ", (lyrics ?? []).Where(line => line.Length > 0));
}
