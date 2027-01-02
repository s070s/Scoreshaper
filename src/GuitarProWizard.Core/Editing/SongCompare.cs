using AlphaTab.Model;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What differs in one bar of one track name: the track of each song (0-based) and the bar of each (1-based, as the musician counts), with the plain words.
/// Bars that only one song has are one line for the whole song: it has no track name, the other song's bar is 0 and <see cref="BarCount"/> says how many.
/// </summary>
public sealed record BarDifference(string TrackName, int FirstTrack, int SecondTrack, int FirstBar, int SecondBar, string What, int BarCount = 1)
{
    public int BarNumber => FirstBar > 0 ? FirstBar : SecondBar;

    /// <summary>The line as the list shows it.</summary>
    public string Words
    {
        get
        {
            if (TrackName.Length == 0)
            {
                return What;
            }

            string moved = FirstBar == SecondBar ? "" : $" (bar {SecondBar} in the second song)";
            return $"{TrackName}, bar {FirstBar}{moved}: {What}";
        }
    }
}

/// <summary>One link of the Compare list: its words, which song it opens, and the track and bar there (both from 0).</summary>
public sealed record CompareLink(string Words, bool IsSecond, int Track, int Bar);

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
            string bars = Counts.Of(BarsThatDiffer, "bar", "differs", "differ");
            string answer = $"{bars}, by pitch or length, in the {tracks} that both songs have by name.";
            if (Differences.Count == 0)
            {
                answer = $"No bar differs by pitch or length in the {tracks} that both songs have by name.";
            }
            else if (HasMorePlacesThanBars)
            {
                answer = $"{bars}, by pitch or length ({PlacesThatDiffer} places in the {tracks} that both songs have by name).";
            }

            // Without a track of the same name nothing was compared.
            return TracksCompared == 0 ? answer : $"{answer} {WhatIsCompared}";
        }
    }

    /// <summary>True when a bar differs in more than one track.</summary>
    public bool HasMorePlacesThanBars => PlacesThatDiffer > BarsThatDiffer;

    private int BarsInOneSongOnly => Differences.Where(difference => difference.TrackName.Length == 0).Sum(difference => difference.BarCount);

    private int PlacesThatDiffer => Differences.Count(difference => difference.TrackName.Length > 0) + BarsInOneSongOnly;

    private int BarsThatDiffer =>
        Differences.Where(difference => difference.TrackName.Length > 0).DistinctBy(difference => (difference.FirstBar, difference.SecondBar)).Count() + BarsInOneSongOnly;

    /// <summary>The links of the listed differences: one for each song that has the bar.</summary>
    public IReadOnlyList<CompareLink> Links => [.. Differences.Take(SongCompare.MostDifferencesListed).SelectMany(LinksOf)];

    private static IEnumerable<CompareLink> LinksOf(BarDifference difference)
    {
        if (difference.FirstBar > 0)
        {
            yield return new CompareLink(difference.Words, false, difference.FirstTrack, difference.FirstBar - 1);
        }

        if (difference.SecondBar > 0)
        {
            yield return new CompareLink(difference.Words, true, difference.SecondTrack, difference.SecondBar - 1);
        }
    }
}

/// <summary>
/// Compare two songs (the files panel's Compare…): for every track name both songs have, each bar's notes are compared by pitch, place and length.
/// The bars of the two songs are matched first, once for all tracks, so an inserted or deleted bar does not move every bar behind it.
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

    // Guitar Pro 5 and older cut a track name to 40 letters. A few fewer count too: spaces at the end fall away, and a letter such as an umlaut can take two bytes.
    private const int CutNameLength = 40;
    private const int LettersACutNameCanLose = 4;

    // Tracks of one name belong together when at least one bar in this many is the same in both.
    private const int SameBarShare = 4;

    /// <summary>What the status line says when the two songs could not be compared.</summary>
    public const string FailedSentence = "The songs could not be compared.";

    /// <summary>What the status line says while the two songs are read.</summary>
    public static string WaitingSentence(string firstPath, string secondPath)
    {
        var (first, second) = NamesOf(firstPath, secondPath);
        return $"Comparing {first} with {second}…";
    }

    /// <summary>
    /// What the Compare window calls the two songs: their file names. Two equal names get their folder behind them, and the whole folder
    /// path when the folders are named alike too.
    /// </summary>
    public static (string First, string Second) NamesOf(string firstPath, string secondPath)
    {
        string firstName = Path.GetFileName(firstPath);
        string secondName = Path.GetFileName(secondPath);
        if (!firstName.Equals(secondName, StringComparison.OrdinalIgnoreCase))
        {
            return (firstName, secondName);
        }

        string firstFolder = Path.GetDirectoryName(Path.GetFullPath(firstPath)) ?? "";
        string secondFolder = Path.GetDirectoryName(Path.GetFullPath(secondPath)) ?? "";
        if (!Path.GetFileName(firstFolder).Equals(Path.GetFileName(secondFolder), StringComparison.OrdinalIgnoreCase))
        {
            firstFolder = Path.GetFileName(firstFolder);
            secondFolder = Path.GetFileName(secondFolder);
        }

        return ($"{firstName} ({firstFolder})", $"{secondName} ({secondFolder})");
    }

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

    /// <summary>
    /// The differing bars of the tracks both songs have by name (names match without regard to capitals; of the tracks of a name that repeats, those with the most
    /// equal bars belong together, and the rest is paired in order).
    /// A name that an older format cut off matches the long one too, after every equal name has its partner.
    /// </summary>
    public static SongComparison Find(Score first, Score second)
    {
        var firstMusic = MusicReader.Read(first, Enumerable.Range(0, first.Tracks.Count).ToList(), CompareMode.NotesAndRhythm, countsDrumPairsAsOne: true);
        var secondMusic = MusicReader.Read(second, Enumerable.Range(0, second.Tracks.Count).ToList(), CompareMode.NotesAndRhythm, countsDrumPairsAsOne: true);
        var firstTracks = firstMusic.Tracks.ToList();
        var secondTracks = secondMusic.Tracks.ToList();
        var pairs = new List<(TrackMusic First, TrackMusic Second)>();
        TakePairs(firstTracks, secondTracks, SameName, pairs);
        TakePairs(firstTracks, secondTracks, IsCutName, pairs);
        pairs = [.. pairs.OrderBy(pair => pair.First.TrackIndex)];

        var differences = pairs.Count == 0 ? [] : CompareBars(pairs);
        return new SongComparison(differences, ShownNames(first, firstTracks), ShownNames(second, secondTracks), pairs.Count, "");
    }

    private static List<string> ShownNames(Score score, List<TrackMusic> tracks)
    {
        var names = ShownTrackNames.Of(score);
        return [.. tracks.Select(track => names[track.TrackIndex])];
    }

    /// <summary>
    /// Pairs the tracks whose names belong together; both leave their list. A track that has the choice takes the one with the most equal bars, since a track that
    /// was deleted or moved shifts the order; tracks with too few equal bars (a transposed copy) are paired in order. A drum track has only drum tracks to choose from.
    /// </summary>
    private static void TakePairs(List<TrackMusic> first, List<TrackMusic> second, Func<string, string, bool> belong, List<(TrackMusic First, TrackMusic Second)> pairs)
    {
        var byName = first.SelectMany(_ => second, (track, other) => (First: track, Second: other)).Where(pair => belong(pair.First.Name, pair.Second.Name)).ToList();
        var choicesOfFirst = byName.CountBy(pair => pair.First).ToDictionary();
        var choicesOfSecond = byName.CountBy(pair => pair.Second).ToDictionary();
        bool HasChoice((TrackMusic First, TrackMusic Second) pair) => choicesOfFirst[pair.First] > 1 || choicesOfSecond[pair.Second] > 1;

        var repeating = byName.Where(HasChoice).Where(pair => pair.First.IsDrums == pair.Second.IsDrums).ToList();
        // A stable sort: equal counts stay in track order.
        var byMusic = repeating.Select(pair => (Pair: pair, Count: EqualBars(pair.First, pair.Second))).Where(choice => choice.Count > 0).OrderByDescending(choice => choice.Count);
        foreach (var pair in byMusic.Select(choice => choice.Pair).Concat(repeating).Concat(byName.Where(pair => !HasChoice(pair))))
        {
            if (first.Contains(pair.First) && second.Contains(pair.Second))
            {
                first.Remove(pair.First);
                second.Remove(pair.Second);
                pairs.Add(pair);
            }
        }
    }

    /// <summary>How many bars with notes the two tracks share, wherever they stand, each counted once; 0 when they are too few to say that the tracks belong together.</summary>
    private static int EqualBars(TrackMusic first, TrackMusic second)
    {
        var firstBars = first.Bars.Where(bar => !bar.IsEmpty).ToList();
        var left = second.Bars.Where(bar => !bar.IsEmpty).CountBy(bar => bar, SameNotes.Comparer).ToDictionary(SameNotes.Comparer);
        int fewestBars = Math.Min(firstBars.Count, left.Values.Sum());
        int equal = 0;
        foreach (var bar in firstBars)
        {
            if (left.TryGetValue(bar, out int count) && count > 0)
            {
                left[bar] = count - 1;
                equal++;
            }
        }

        return equal * SameBarShare >= fewestBars ? equal : 0;
    }

    /// <summary>Two bars are the same when their notes are.</summary>
    private sealed class SameNotes : IEqualityComparer<BarMusic>
    {
        public static SameNotes Comparer { get; } = new();

        public bool Equals(BarMusic? first, BarMusic? second) => first is not null && second is not null && first.Notes.SequenceEqual(second.Notes);

        public int GetHashCode(BarMusic bar)
        {
            var hash = new HashCode();
            foreach (var note in bar.Notes)
            {
                hash.Add(note);
            }

            return hash.ToHashCode();
        }
    }

    /// <summary>One name is the beginning of the other, and is as long as an older format leaves a name it cuts.</summary>
    private static bool IsCutName(string first, string second)
    {
        string[] names = [.. new[] { first.Trim(), second.Trim() }.OrderBy(name => name.Length)];
        bool isCutLength = names[0].Length is >= CutNameLength - LettersACutNameCanLose and <= CutNameLength;
        return isCutLength && names[1].StartsWith(names[0], StringComparison.OrdinalIgnoreCase);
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
            string places = comparison.HasMorePlacesThanBars ? " places" : "";
            string shown = comparison.Differences.Count > MostDifferencesListed ? $" The first {MostDifferencesListed}{places} are listed." : "";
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

    /// <summary>Bar by bar between the matched places; the bars the longer stretch has left over are only in that song.</summary>
    private static List<BarDifference> CompareBars(List<(TrackMusic First, TrackMusic Second)> pairs)
    {
        int firstCount = pairs[0].First.Bars.Count;
        int secondCount = pairs[0].Second.Bars.Count;
        var differences = new List<BarDifference>();
        int firstBar = 0;
        int secondBar = 0;
        // The end of both songs closes the last stretch.
        foreach (var (matchFirst, matchSecond) in MatchedBars(pairs, firstCount, secondCount).Append((firstCount, secondCount)))
        {
            int shared = Math.Min(matchFirst - firstBar, matchSecond - secondBar);
            for (int step = 0; step < shared; step++)
            {
                differences.AddRange(DifferencesOfBars(pairs, firstBar + step, secondBar + step));
            }

            if (matchFirst - firstBar > shared)
            {
                differences.Add(OnlyInOneSong(pairs[0], false, firstBar + shared, matchFirst));
            }

            if (matchSecond - secondBar > shared)
            {
                differences.Add(OnlyInOneSong(pairs[0], true, secondBar + shared, matchSecond));
            }

            // Matched bars may still differ in some tracks.
            if (matchFirst < firstCount && matchSecond < secondCount)
            {
                differences.AddRange(DifferencesOfBars(pairs, matchFirst, matchSecond));
            }

            (firstBar, secondBar) = (matchFirst + 1, matchSecond + 1);
        }

        return differences;
    }

    /// <summary>
    /// The pairs of bars (from 0), rising in both songs, that have the most points: one for each track with the same notes in both. At equal points the pairs
    /// with the same bar number win.
    /// </summary>
    private static List<(int First, int Second)> MatchedBars(List<(TrackMusic First, TrackMusic Second)> pairs, int firstCount, int secondCount)
    {
        // A point weighs more than all equal bar numbers together, so the numbers only settle a tie.
        int pointWeight = Math.Min(firstCount, secondCount) + 1;
        int[][] best = [.. Enumerable.Range(0, firstCount + 1).Select(_ => new int[secondCount + 1])];
        int[][] weights = [.. Enumerable.Range(0, firstCount).Select(_ => new int[secondCount])];
        for (int first = 0; first < firstCount; first++)
        {
            for (int second = 0; second < secondCount; second++)
            {
                int points = pairs.Count(pair => HaveSameNotes(pair.First.Bars[first], pair.Second.Bars[second]));
                weights[first][second] = points == 0 ? 0 : (points * pointWeight) + (first == second ? 1 : 0);
                int skipped = Math.Max(best[first][second + 1], best[first + 1][second]);
                best[first + 1][second + 1] = Math.Max(skipped, best[first][second] + weights[first][second]);
            }
        }

        return ReadMatches(best, weights);
    }

    private static List<(int First, int Second)> ReadMatches(int[][] best, int[][] weights)
    {
        var matches = new List<(int First, int Second)>();
        int first = weights.Length;
        int second = best[0].Length - 1;
        while (first > 0 && second > 0)
        {
            int weight = weights[first - 1][second - 1];
            if (weight > 0 && best[first][second] == best[first - 1][second - 1] + weight)
            {
                matches.Add((--first, --second));
            }
            else if (best[first][second] == best[first - 1][second])
            {
                first--;
            }
            else
            {
                second--;
            }
        }

        matches.Reverse();
        return matches;
    }

    private static bool HaveSameNotes(BarMusic first, BarMusic second) => !first.IsEmpty && !second.IsEmpty && first.Notes.SequenceEqual(second.Notes);

    private static IEnumerable<BarDifference> DifferencesOfBars(List<(TrackMusic First, TrackMusic Second)> pairs, int firstBar, int secondBar)
    {
        foreach (var (first, second) in pairs)
        {
            if (WhatDiffers(first.Bars[firstBar], second.Bars[secondBar]) is { } what)
            {
                yield return new BarDifference(first.Name, first.TrackIndex, second.TrackIndex, firstBar + 1, secondBar + 1, what);
            }
        }
    }

    private static BarDifference OnlyInOneSong((TrackMusic First, TrackMusic Second) track, bool isSecond, int from, int end)
    {
        string bars = end - from == 1 ? $"Bar {from + 1} is" : $"Bars {from + 1} to {end} are";
        string song = isSecond ? "second" : "first";
        return new BarDifference(
            "", track.First.TrackIndex, track.Second.TrackIndex, isSecond ? 0 : from + 1, isSecond ? from + 1 : 0, $"{bars} only in the {song} song.", end - from);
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

        // Only a mark for a held note differs. Asked first: the questions below are about pitches and places.
        if (first.Notes.Select(note => (note.Start, note.Pitch, note.Duration)).SequenceEqual(second.Notes.Select(note => (note.Start, note.Pitch, note.Duration))))
        {
            return LengthDiffers;
        }

        // A held note against the same note struck twice has another count of notes, but each pitch sounds as long.
        // Without repeats: one note more or less in a chord changes neither the rhythm nor, when another note has its pitch, the pitches.
        bool isSamePitch = first.Notes.Select(note => note.Pitch).Distinct().Order().SequenceEqual(second.Notes.Select(note => note.Pitch).Distinct().Order())
            || SoundingTimes(first).SequenceEqual(SoundingTimes(second));
        bool isSameShape = first.Notes.Select(note => (note.Start, note.Duration)).Distinct().Order()
            .SequenceEqual(second.Notes.Select(note => (note.Start, note.Duration)).Distinct().Order());
        if (isSameShape)
        {
            // Notes start and end alike, so only which pitches stand there can differ.
            return PitchDiffers;
        }

        return isSamePitch ? LengthDiffers : PitchAndLengthDiffer;
    }

    private static IEnumerable<(int Pitch, int Ticks)> SoundingTimes(BarMusic bar) =>
        bar.Notes.GroupBy(note => note.Pitch).Select(pitch => (pitch.Key, pitch.Sum(note => note.Duration))).Order();
}
