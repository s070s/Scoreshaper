using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Tracks;

/// <summary>alphaTab keeps shared static state while loading, so these tests run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AlphaTabCollection
{
    public const string Name = "alphaTab";
}

/// <summary>Small multi-track songs and note counting helpers for the track tests.</summary>
public static class TrackSongs
{
    private const string GuitarPart = "\\track \"Guitar\" :4 0.6 12.1 5.3 r | r r r r |";
    private const string SecondGuitarPart = "\\track \"Rhythm Guitar\" :4 3.5 r 2.4 r | 0.6 r r r |";
    private const string BassPart = "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 r r | r r r r |";
    private const string HighBassPart = "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 5.1 7.1 r r | r r r r |";
    private const string SecondDrumPart = "\\track \"Cymbals\" \\instrument percussion :4 49 r 42 r | r r r r |";
    private const string DrumPart = "\\track \"Drums\" \\instrument percussion :4 36 38 42 r | r r r r |";

    /// <summary>Guitar (3 notes: E2, E5, C4), Bass (2 notes: E1, G1), Drums (3 notes: 36, 38, 42); 2 bars each.</summary>
    public static Score GuitarBassDrums() => Build(GuitarPart, BassPart, DrumPart);

    /// <summary>Guitar (3 notes) and Rhythm Guitar (3 notes: D3, E3, E2) with the same tuning.</summary>
    public static Score TwoGuitars() => Build(GuitarPart, SecondGuitarPart);

    /// <summary>Bass first, then Guitar: the guitar's E5 cannot fit on a bass string.</summary>
    public static Score BassThenGuitar() => Build(BassPart, GuitarPart);

    /// <summary>Guitar then Bass (2 notes: C3, D3): the bass notes must be re-fretted to guitar strings.</summary>
    public static Score GuitarThenBass() => Build(GuitarPart, HighBassPart);

    /// <summary>Two drum tracks with different sounds (36, 38, 42 and 49, 42).</summary>
    public static Score TwoDrumTracks() => Build(DrumPart, SecondDrumPart);

    /// <summary>Count guitar tracks that each have notes in bar 1.</summary>
    public static Score ManyGuitars(int count)
    {
        var parts = Enumerable.Range(1, count).Select(number => $"\\track \"G{number}\" :4 0.6 r r r |");
        return Build(parts.ToArray());
    }

    public static Score Build(params string[] trackParts) =>
        TestSongs.FromAlphaTex("\\title \"Song\" . " + string.Join(" ", trackParts));

    public static IEnumerable<Note> Notes(Track track) =>
        track.Staves
            .SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices)
            .SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Notes);

    public static int NoteCount(Track track) => Notes(track).Count();

    /// <summary>Sounding pitches, low to high; drum notes give their drum sound number.</summary>
    public static List<int> SortedPitches(Track track) =>
        Notes(track).Select(SoundingPitch).Order().ToList();

    private static int SoundingPitch(Note note)
    {
        int pitch = MusicReader.SoundingPitch(note);
        var articulations = note.Beat.Voice.Bar.Staff.Track.PercussionArticulations;
        bool isDrumIndex = note.IsPercussion && pitch < articulations.Count;
        return isDrumIndex ? (int)articulations[pitch].OutputMidiNumber : pitch;
    }

    public static string[] Names(Score score) => score.Tracks.Select(track => track.Name).ToArray();

    /// <summary>Exports to Guitar Pro 7 and loads again, proving the changed score is still valid.</summary>
    public static Score RoundTrip(Score score) => ScoreReader.Load(AlphaTabBytes.ExportGuitarPro(score));
}
