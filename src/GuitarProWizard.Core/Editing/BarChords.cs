using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The chord of each bar, for the generators that follow the harmony: read from a typed progression (chord names such as "Am F C G", one chord for each
/// bar, repeating when the bars outnumber the chords; "-" is no chord) or, when nothing is typed, from the chord names written above the song's beats (the
/// first one in each bar; the chosen track first, then the others; <see cref="Read"/> can list the bars that have more than one). A typed chord is a name or, in the key the tool uses, a Roman numeral (I, ii, V7, bVII: a
/// small numeral is a minor chord); a numeral above a beat is read in the song's own key. A bar with no chord, and a name that is not a chord, give null; the
/// names that are not chords are listed.
/// </summary>
public static partial class BarChords
{
    private const string NoChordWord = "-";
    private const int OctaveForParsing = 4;
    private const int NotesOfANumeralScale = 7;

    private static readonly char[] Separators = [' ', ',', '|', '	'];
    private static readonly string[] Degrees = ["I", "II", "III", "IV", "V", "VI", "VII"];

    // Short names that players write for a chord kind; the longer names come from the chord kinds' own suffixes.
    private static readonly (string Written, string Quality)[] Aliases =
        [("min", "Minor"), ("-", "Minor"), ("M7", "Major 7"), ("Δ", "Major 7"), ("°", "Diminished"), ("ø", "Half-diminished 7")];

    // The steps of the major scale above the key note that the numerals I to VII stand for.
    private static readonly int[] NumeralSteps = [0, 2, 4, 5, 7, 9, 11];

    [GeneratedRegex(@"^([A-G][#b]?)(.*?)(?:/([A-G][#b]?))?$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^([b#]?)(VII|VI|IV|V|III|II|I|vii|vi|iv|v|iii|ii|i)(.*?)(?:/([A-G][#b]?))?$", RegexOptions.CultureInvariant)]
    private static partial Regex RomanPattern();

    // What may follow the chord kind, as ChordLabel and ChordToken write it: one added interval ("add9", "(add9)", "(b9)"), the left-out tones
    // ("(no1,no5)") and an inversion such as "^1" (1 = the next tone lowest).
    [GeneratedRegex(@"^(?<kind>.*?)(?:\(add(?<added>[#b]?\d+)\)|add(?<added>9|11|13)|\((?<added>b9|#9|#11|b13)\))?(?:\((?<left>no[135](?:,no[135])*)\))?(?:\^(?<inversion>\d))?$", RegexOptions.CultureInvariant)]
    private static partial Regex ExtrasPattern();

    /// <summary>
    /// The chord a name such as "Am7", "F#m7b5" or "C/E" says, or, when <paramref name="keyClass"/> (the major key's note, 0-11) is given, a Roman numeral in that
    /// key such as "vi" or "V7"; null when it is not a chord ScoreShaper knows.
    /// </summary>
    public static ChordSpec? Parse(string? name, int? keyClass = null) => ParseName(name) ?? (keyClass is { } key ? ParseRoman(name, key, NumeralSteps) : null);

    /// <summary>The chord a name says or a Roman numeral in a key whose seven scale notes are <paramref name="degreeSteps"/> semitones above the key note (so I to VII follow that scale); null when it is not a chord.</summary>
    internal static ChordSpec? Parse(string? name, int keyClass, IReadOnlyList<int> degreeSteps) => ParseName(name) ?? ParseRoman(name, keyClass, degreeSteps);

    private static ChordSpec? ParseName(string? name)
    {
        var match = NamePattern().Match(ChordNames.WithTypedSigns((name ?? "").Trim()));
        if (!match.Success || !TryPitchClass(match.Groups[1].Value, out int root))
        {
            return null;
        }

        if (SplitExtras(match.Groups[2].Value.Trim()) is not { } extras)
        {
            return null;
        }

        var quality = NameQuality(extras.Kind);
        return SpecOf(root, quality, extras, BassOf(match.Groups[3]));
    }

    private static ChordSpec? ParseRoman(string? name, int keyClass, IReadOnlyList<int> degreeSteps)
    {
        var match = RomanPattern().Match(ChordNames.WithTypedSigns((name ?? "").Trim()));
        if (!match.Success)
        {
            return null;
        }

        string numeral = match.Groups[2].Value;
        bool isSmall = char.IsLower(numeral[0]);
        int step = degreeSteps[Array.IndexOf(Degrees, numeral.ToUpperInvariant())];
        int accidental = match.Groups[1].Value switch { "b" => -1, "#" => 1, _ => 0 };
        if (SplitExtras(match.Groups[3].Value) is not { } extras)
        {
            return null;
        }

        int root = KeyNames.Modulo(keyClass + step + accidental, MusicLimits.SemitonesPerOctave);
        return SpecOf(root, RomanQuality(isSmall, extras.Kind), extras, BassOf(match.Groups[4]));
    }

    private static int? BassOf(Group note) => note.Success && TryPitchClass(note.Value, out int bassClass) ? bassClass : null;

    private static ChordSpec? SpecOf(int root, ChordQuality? quality, Extras extras, int? bass) => quality is null
        ? null
        : Checked(new ChordSpec(root, quality)
        {
            Bass = bass,
            Added = extras.Added,
            Inversion = extras.Inversion,
            OmitRoot = extras.LeftOut.Contains("no1"),
            OmitThird = extras.LeftOut.Contains("no3"),
            OmitFifth = extras.LeftOut.Contains("no5"),
        });

    /// <summary>A typed chord word as its parts (<see cref="ChordToken"/>), or null when it is not a chord ScoreShaper knows.</summary>
    internal static ChordToken? TokenOf(string? word)
    {
        string text = ChordNames.WithTypedSigns((word ?? "").Trim());
        if (text == NoChordWord)
        {
            return ChordToken.NoChordToken;
        }

        // The chord rows have no choice for a power chord, a left-out tone or the bass of a numeral, so such a word stays typed text.
        if (Parse(text, 0) is not { } spec || spec.Quality == ChordQualities.Power || spec.OmitRoot || spec.OmitThird || spec.OmitFifth)
        {
            return null;
        }

        var name = NamePattern().Match(text);
        if (name.Success && TryPitchClass(name.Groups[1].Value, out _))
        {
            return new ChordToken(name.Groups[1].Value, spec.Quality.Name, spec.Added, name.Groups[3].Value, spec.Inversion);
        }

        if (spec.Bass is not null)
        {
            return null;
        }

        var roman = RomanPattern().Match(text);
        return new ChordToken(roman.Groups[1].Value + roman.Groups[2].Value.ToUpperInvariant(), spec.Quality.Name, spec.Added, "", spec.Inversion);
    }

    private static ChordQuality? NameQuality(string suffix) =>
        suffix == ChordQualities.Power.Suffix ? ChordQualities.Power
        : ChordQualities.All.FirstOrDefault(kind => kind.Suffix == suffix) ?? ChordQualities.Find(Aliases.FirstOrDefault(alias => alias.Written == suffix).Quality);

    private static ChordQuality? RomanQuality(bool isSmall, string suffix) =>
        ChordQualities.All.FirstOrDefault(kind => kind.IsMinor == isSmall && kind.RomanSuffix == suffix);

    /// <summary>A suffix as its parts: the chord kind's letters, the added interval, the left-out tones and the inversion.</summary>
    private sealed record Extras(string Kind, string Added, string[] LeftOut, int Inversion);

    /// <summary>Null when the added interval is not one ScoreShaper adds.</summary>
    private static Extras? SplitExtras(string suffix)
    {
        var match = ExtrasPattern().Match(suffix);
        string added = match.Groups["added"].Success ? match.Groups["added"].Value : ChordQualities.NoAddition;
        int inversion = match.Groups["inversion"].Success ? match.Groups["inversion"].Value[0] - '0' : 0;
        return ChordQualities.AdditionNames.Contains(added) ? new Extras(match.Groups["kind"].Value, added, match.Groups["left"].Value.Split(','), inversion) : null;
    }

    private static ChordSpec? Checked(ChordSpec spec) => spec.Problem().Length == 0 ? spec : null;

    /// <summary>"" when every word of a typed progression is a chord name, a Roman numeral or "-", else the sentence that names the first word that is not.</summary>
    public static string TypedProblem(string text)
    {
        string? unknown = text.Split(Separators, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(word => word != NoChordWord && Parse(word, 0) is null);
        return unknown is null ? "" : $"{unknown} is not a chord: type names such as Am7, F#m or C/E (or Roman numerals such as vi or V7), or - for no chord.";
    }

    /// <summary>The chords with each bar that has none given the chord before it (a bar before the first chord stays without one).</summary>
    public static List<ChordSpec?> CarryForward(IReadOnlyList<ChordSpec?> chords)
    {
        var carried = new List<ChordSpec?>();
        ChordSpec? current = null;
        foreach (var chord in chords)
        {
            current = chord ?? current;
            carried.Add(current);
        }

        return carried;
    }

    /// <summary>
    /// The chord of each of <paramref name="count"/> bars from <paramref name="firstBar"/> of <paramref name="staff"/>'s track. <paramref name="unknown"/> gets a
    /// sentence part for each name that is not a chord. <paramref name="typedKey"/> is the key the tool uses: with it, typed words may be Roman numerals
    /// counted in that key (see <see cref="NumeralScale"/>), and numerals above the beats are read in the key of their bar. <paramref name="severalChords"/>,
    /// when given, gets the number of each bar that has more than one different chord name (none with typed chords).
    /// </summary>
    public static List<ChordSpec?> Read(
        Score score, Staff staff, int firstBar, int count, string typed, List<string> unknown, ScaleChoice? typedKey = null, List<int>? severalChords = null)
    {
        var tokens = typed.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        ScaleChoice? typedNumeralKey = typedKey is { } key && tokens.Length > 0 ? NumeralScale(score, key, [.. Enumerable.Range(firstBar, count)]) : null;
        var songScales = new SongScales(score);

        var chords = new List<ChordSpec?>();
        for (int offset = 0; offset < count; offset++)
        {
            List<string> written = tokens.Length > 0 ? [] : NamesInBar(score, staff, firstBar + offset);
            if (written.Where(word => !IsNoChord(word)).Distinct(StringComparer.Ordinal).Count() > 1)
            {
                severalChords?.Add(firstBar + offset + 1);
            }

            string? name = tokens.Length > 0 ? tokens[offset % tokens.Length] : written.FirstOrDefault();
            bool isNoChord = name is not null && IsNoChord(name);
            // A numeral above a beat is counted in the key of that beat's bar.
            bool isAboveBeat = typedKey is not null && tokens.Length == 0 && name is not null;
            var numeralKey = isAboveBeat ? songScales.At(firstBar + offset) : typedNumeralKey;
            var chord = name is null || isNoChord ? null : ParseIn(name, numeralKey);
            if (name is not null && !isNoChord && chord is null)
            {
                unknown.Add($"{name} (bar {firstBar + offset + 1})");
            }

            chords.Add(chord);
        }

        return chords;
    }

    /// <summary>Whether the word is a chord name whose root or bass is written with this sign ('b' or '#').</summary>
    internal static bool HasSign(string word, char sign)
    {
        var name = NamePattern().Match(ChordNames.WithTypedSigns(word));
        return name.Success && (name.Groups[1].Value.EndsWith(sign) || name.Groups[3].Value.EndsWith(sign));
    }

    /// <summary>The chords as a tool's sentence lists them: "Am F C G", with "-" for a bar without one.</summary>
    internal static string Names(IEnumerable<ChordSpec?> chords, bool useFlats) =>
        string.Join(" ", chords.Select(chord => chord is null ? NoChordWord : ChordLabel.Name(chord, useFlats)));

    /// <summary>
    /// The sentence about the first typed numeral with "b" whose step is lower in the key than in major already (bVI in a minor key), or "": such a numeral
    /// gives one semitone less than the major key would, which the person who typed it may not expect.
    /// </summary>
    internal static string LoweredNumeralNote(Score score, string typed, ScaleChoice key, bool useFlats, IReadOnlyCollection<int> touchedBars)
    {
        var scale = NumeralScale(score, key, touchedBars);
        foreach (string word in ChordNames.WithTypedSigns(typed).Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            var match = RomanPattern().Match(word);
            if (!match.Success || match.Groups[1].Value != "b" || ParseIn(word, scale) is not { } chord)
            {
                continue;
            }

            int degree = Array.IndexOf(Degrees, match.Groups[2].Value.ToUpperInvariant());
            if (scale.Scale.Intervals[degree] != NumeralSteps[degree] - 1)
            {
                continue;
            }

            string scaleName = scale.Scale.Name == DiatonicStep.NaturalMinorName ? "minor" : scale.Scale.Name;
            string inMajor = KeyNames.PitchClassName(KeyNames.Modulo(scale.Root + NumeralSteps[degree] - 1, MusicLimits.SemitonesPerOctave), useFlats);
            return $"{word} counts from the {scaleName} scale and is {KeyNames.PitchClassName(chord.Root, useFlats)} here; for {inMajor} choose {word[1..]}.";
        }

        return "";
    }

    /// <summary>The scale numerals are counted in: the key's own when it has seven notes, else major, or natural minor in a song written in minor.</summary>
    private static ScaleChoice NumeralScale(Score score, ScaleChoice key, IReadOnlyCollection<int> touchedBars) =>
        key.Scale.Intervals.Count == NotesOfANumeralScale ? key : new ScaleChoice(DiatonicStep.SongScaleOf(score, touchedBars).Scale, key.Root);

    internal static ChordSpec? ParseIn(string name, ScaleChoice? key) =>
        key is { } scale ? Parse(name, scale.Root, scale.Scale.Intervals) : Parse(name);

    private static bool IsNoChord(string name) => name == NoChordWord || string.Equals(name, ChordName.NoChord, StringComparison.OrdinalIgnoreCase);

    /// <summary>The chord names written above the beats of the bar, in order of time: of the chosen track, or else of the first other one that has any.</summary>
    private static List<string> NamesInBar(Score score, Staff staff, int barIndex)
    {
        var staves = new[] { staff }.Concat(score.Tracks.SelectMany(track => track.Staves).Where(other => other != staff));
        foreach (var candidate in staves.Where(candidate => barIndex < candidate.Bars.Count))
        {
            var beats = candidate.Bars[barIndex].Voices.SelectMany(voice => voice.Beats).OrderBy(beat => beat.DisplayStart);
            var names = beats.Where(beat => !string.IsNullOrEmpty(beat.ChordId) && candidate.Chords?.Has(beat.ChordId!) == true)
                .Select(beat => (candidate.Chords!.Get(beat.ChordId!)?.Name ?? "").Trim())
                .Where(name => name.Length > 0)
                .ToList();
            if (names.Count > 0)
            {
                return names;
            }
        }

        // A chord of the map that no beat starts on is kept as a text.
        return [.. MapChordNames.TextsInBar(score, barIndex)];
    }

    private static bool TryPitchClass(string note, out int pitchClass)
    {
        bool isNote = NoteNames.TryParse(note + OctaveForParsing, out int pitch);
        pitchClass = KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave);
        return isNote;
    }
}
