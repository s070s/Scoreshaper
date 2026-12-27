using AlphaTab.Model;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>What differs in one bar of one track name: the track of each song (0-based) and the bar (1-based, as the musician counts), with the plain words.</summary>
public sealed record BarDifference(string TrackName, int FirstTrack, int SecondTrack, int BarNumber, string What);

/// <summary>The bars that differ between two songs, the tracks that only one of them has, and the sentence of a song that could not be read (then nothing else is set).</summary>
public sealed record SongComparison(
    IReadOnlyList<BarDifference> Differences,
    IReadOnlyList<string> TracksOnlyInFirst,
    IReadOnlyList<string> TracksOnlyInSecond,
    int TracksCompared,
    string Message)
{
    private const string WhatIsCompared =
        "Only the notes are compared: pitch, place and length. Strings, playing marks, the loudness of the notes, fingerings, texts, chord names, lyrics, "
        + "sections, tempo, key and time signatures, repeats, endings, jumps, tuning, sounds and volume are not compared.";

    /// <summary>The sentences over the list, with the counts in agreement: "1 bar differs, by pitch or length, in the 1 track that both songs have by name.",
    /// "No bar differs by pitch or length in the 2 tracks that both songs have by name.", each followed by what is not compared.</summary>
    public string CountSentence
    {
        get
        {
            string tracks = Counts.Of(TracksCompared, "track");
            string answer = Differences.Count == 0
                ? $"No bar differs by pitch or length in the {tracks} that both songs have by name."
                : $"{Counts.Of(Differences.Count, "bar", "differs", "differ")}, by pitch or length, in the {tracks} that both songs have by name.";
            // Without a track of the same name nothing was compared.
            return TracksCompared == 0 ? answer : $"{answer} {WhatIsCompared}";
        }
    }
}

/// <summary>
/// Compare two songs (the files panel's Compare…): for every track name both songs have, each bar's notes are compared by pitch, place and length.
/// A copy that was transposed is different in every bar that has notes. Nothing is written or changed in either song: the songs are only read.
/// </summary>
public static class SongCompare
{
    /// <summary>The sentence when the same file is chosen twice.</summary>
    public const string SameFile = "Choose two different songs to compare.";

    /// <summary>The Compare window lists this many differences at most (a transposed copy differs in every bar); the text says how many more there are.</summary>
    public const int MostDifferencesListed = 60;

    private const string OnlyInFirst = "notes only in the first song";
    private const string OnlyInSecond = "notes only in the second song";
    private const string PitchDiffers = "pitch differs";
    private const string LengthDiffers = "length or place differs";
    private const string PitchAndLengthDiffer = "pitch and length differ";
    private const string BarMissingInSecond = "the second song has no such bar";
    private const string BarMissingInFirst = "the first song has no such bar";

    /// <summary>Reads both song files (any kind the Editor opens) and compares them; a file that cannot be read gives its plain sentence in <see cref="SongComparison.Message"/>.</summary>
    public static SongComparison Run(string firstPath, string secondPath)
    {
        if (Path.GetFullPath(firstPath).Equals(Path.GetFullPath(secondPath), StringComparison.OrdinalIgnoreCase))
        {
            return Failed(SameFile);
        }

        var first = EditorSongs.Open(firstPath, "", "");
        if (first.Song is null)
        {
            return Failed(first.Message);
        }

        var second = EditorSongs.Open(secondPath, "", "");
        return second.Song is null ? Failed(second.Message) : Find(first.Song.Score, second.Song.Score);
    }

    /// <summary>The differing bars of the tracks both songs have by name (names match without regard to capitals; a name that repeats pairs the tracks in order).</summary>
    public static SongComparison Find(Score first, Score second)
    {
        var firstMusic = MusicReader.Read(first, Enumerable.Range(0, first.Tracks.Count).ToList(), CompareMode.NotesAndRhythm);
        var secondMusic = MusicReader.Read(second, Enumerable.Range(0, second.Tracks.Count).ToList(), CompareMode.NotesAndRhythm);
        var secondTracks = secondMusic.Tracks.ToList();
        var differences = new List<BarDifference>();
        var onlyInFirst = new List<string>();
        int compared = 0;
        foreach (var firstTrack in firstMusic.Tracks)
        {
            var partner = secondTracks.FirstOrDefault(track => SameName(track.Name, firstTrack.Name));
            if (partner is null)
            {
                onlyInFirst.Add(firstTrack.Name);
                continue;
            }

            secondTracks.Remove(partner);
            compared++;
            differences.AddRange(CompareTracks(firstTrack, partner));
        }

        differences.Sort((left, right) => left.BarNumber != right.BarNumber ? left.BarNumber.CompareTo(right.BarNumber) : left.FirstTrack.CompareTo(right.FirstTrack));
        return new SongComparison(differences, onlyInFirst, secondTracks.Select(track => track.Name).ToList(), compared, "");
    }

    /// <summary>The sentences of the Compare window, each a paragraph of its own: track names come from the songs, so no sign in them is read as layout.</summary>
    public static IReadOnlyList<HelpBlock> Sentences(SongComparison comparison, string firstName, string secondName)
    {
        var lines = new List<string> { $"First song: {firstName}", $"Second song: {secondName}" };
        if (comparison.TracksCompared == 0)
        {
            lines.Add("The two songs have no track with the same name, so there is nothing to compare.");
        }
        else if (comparison.Differences.Count == 0)
        {
            lines.Add(comparison.CountSentence);
        }
        else
        {
            string shown = comparison.Differences.Count > MostDifferencesListed ? $" The first {MostDifferencesListed} are listed." : "";
            lines.Add($"{comparison.CountSentence}{shown} A link opens that song in the piano roll at the bar.");
        }

        if (comparison.TracksOnlyInFirst.Count > 0)
        {
            lines.Add($"Only in the first song (not compared): {string.Join(", ", comparison.TracksOnlyInFirst)}.");
        }

        if (comparison.TracksOnlyInSecond.Count > 0)
        {
            lines.Add($"Only in the second song (not compared): {string.Join(", ", comparison.TracksOnlyInSecond)}.");
        }

        return lines.Select(line => new HelpBlock(HelpBlockKind.Paragraph, line)).ToList();
    }

    private static SongComparison Failed(string message) => new([], [], [], 0, message);

    private static bool SameName(string first, string second) => first.Trim().Equals(second.Trim(), StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<BarDifference> CompareTracks(TrackMusic first, TrackMusic second)
    {
        int barCount = Math.Max(first.Bars.Count, second.Bars.Count);
        for (int bar = 0; bar < barCount; bar++)
        {
            string? what = bar >= second.Bars.Count ? BarMissingInSecond : bar >= first.Bars.Count ? BarMissingInFirst : WhatDiffers(first.Bars[bar], second.Bars[bar]);
            if (what is not null)
            {
                yield return new BarDifference(first.Name, first.TrackIndex, second.TrackIndex, bar + 1, what);
            }
        }
    }

    /// <summary>Null when the two bars have the same notes (pitch, place and length); else the words for what differs.</summary>
    private static string? WhatDiffers(BarMusic first, BarMusic second)
    {
        if (first.IsEmpty != second.IsEmpty)
        {
            return first.IsEmpty ? OnlyInSecond : OnlyInFirst;
        }

        if (first.Notes.SequenceEqual(second.Notes))
        {
            return null;
        }

        // A held note against the same note struck twice has another count of notes, but each pitch sounds as long.
        bool isSamePitch = first.Notes.Select(note => note.Pitch).Order().SequenceEqual(second.Notes.Select(note => note.Pitch).Order())
            || SoundingTimes(first).SequenceEqual(SoundingTimes(second));
        bool isSameShape = first.Notes.Select(note => (note.Start, note.Duration)).Order().SequenceEqual(second.Notes.Select(note => (note.Start, note.Duration)).Order());
        if (isSameShape)
        {
            // Same pitches at the same places: only a tie differs, which makes a note longer.
            return isSamePitch ? LengthDiffers : PitchDiffers;
        }

        return isSamePitch ? LengthDiffers : PitchAndLengthDiffer;
    }

    private static IEnumerable<(int Pitch, int Ticks)> SoundingTimes(BarMusic bar) =>
        bar.Notes.GroupBy(note => note.Pitch).Select(pitch => (pitch.Key, pitch.Sum(note => note.Duration))).Order();
}
