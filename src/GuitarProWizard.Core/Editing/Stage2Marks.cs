using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The stage 2 marks and fields of a song as plain text, so a Guitar Pro save can compare the song with the file read back
/// (see <see cref="SongSaver"/>). A mark the song has but the reopened file lacks or has changed is lost; the two marks the
/// writer is known to round (alphaTab 1.8.4: the fast bend style and the drum roll's buzz style) are counted as rounded instead.
/// A mark this class does not list (one the Editor cannot show) is never compared, so it never refuses a save.
/// </summary>
public sealed class Stage2Marks
{
    private const int Decimals = 3; // the reader adds noise such as 19.999999999999996
    internal const string FastBendName = "bend fast style";
    internal const string BuzzRollName = "drum roll buzz style";
    internal const string EmptyBeatTextName = "text on an empty beat";
    internal const string EmptyChordName = "chord name on an empty beat or with an empty chord box";
    internal const string ThinBarreName = "barre with fewer than two dots";
    private const int MostBarsNamed = 5;

    /// <summary>One mark: its plain name, the bar it is in (0 = the song itself) and its value as text.</summary>
    internal sealed record Mark(string Name, int Bar, string Value);

    private readonly Dictionary<string, Mark> byPlace = [];
    private readonly List<string> placeOrder = [];

    private readonly IReadOnlyList<Stage3Mark> stage3Marks;

    private Stage2Marks(IReadOnlyList<Stage3Mark> stage3Marks)
    {
        this.stage3Marks = stage3Marks;
    }

    /// <summary>Every stage 2 mark of the song, as it is now, and every registered stage 3 mark (<paramref name="stage3"/> is for tests; null = <see cref="Stage3Marks.All"/>).</summary>
    public static Stage2Marks Read(Score score, IReadOnlyList<Stage3Mark>? stage3 = null)
    {
        var marks = new Stage2Marks(stage3 ?? Stage3Marks.All);
        marks.ReadSong(score);
        marks.ReadPedals(score);
        foreach (var track in score.Tracks)
        {
            foreach (var staff in track.Staves)
            {
                marks.ReadStaff(staff, $"t{track.Index}.s{staff.Index}");
            }
        }

        return marks;
    }

    /// <summary>"" when the reopened song has every mark, else one sentence naming the first lost mark and its bar.</summary>
    public string LostSentence(Stage2Marks reopened)
    {
        foreach (string place in placeOrder)
        {
            var mark = byPlace[place];
            if (IsRounded(mark.Name) || (reopened.byPlace.TryGetValue(place, out var found) && found.Value == mark.Value))
            {
                continue;
            }

            string where = mark.Bar > 0 ? $" in bar {mark.Bar}" : "";
            return $"The Guitar Pro file would lose the {mark.Name}{where}, so nothing was saved.";
        }

        return "";
    }

    /// <summary>The rounded marks as warning parts ("bend fast style became normal (2 notes)"), none when nothing was rounded.</summary>
    public List<string> RoundedParts(Stage2Marks reopened)
    {
        var parts = new List<string>();
        AddRounded(parts, reopened, FastBendName, "became a normal bend", "note");
        AddRounded(parts, reopened, BuzzRollName, "became a normal roll", "roll");
        AddLeftOut(parts, reopened, EmptyBeatTextName, "Text on an empty beat");
        AddLeftOut(parts, reopened, EmptyChordName, "A chord name on an empty beat or with an empty chord box");
        AddLeftOut(parts, reopened, ThinBarreName, "A barre with fewer than two dots on its fret");
        foreach (var mark in stage3Marks.Where(mark => mark.RoundedWhat is not null))
        {
            AddRounded(parts, reopened, mark.Name, mark.RoundedWhat!, "beat");
        }

        return parts;
    }

    /// <summary>
    /// A mark of an empty beat (no notes) that the writer drops: alphaTab writes such a beat as a plain rest. The part names the bars.
    /// </summary>
    private void AddLeftOut(List<string> parts, Stage2Marks reopened, string name, string what)
    {
        var bars = placeOrder
            .Where(place => byPlace[place].Name == name && !(reopened.byPlace.TryGetValue(place, out var found) && found.Value == byPlace[place].Value))
            .Select(place => byPlace[place].Bar)
            .Distinct()
            .ToList();
        if (bars.Count == 0)
        {
            return;
        }

        string named = string.Join(", ", bars.Take(MostBarsNamed));
        string more = bars.Count > MostBarsNamed ? $" and {bars.Count - MostBarsNamed} more" : "";
        parts.Add($"{what} is left out ({(bars.Count == 1 ? "bar" : "bars")} {named}{more})");
    }
    private void AddRounded(List<string> parts, Stage2Marks reopened, string name, string what, string unit)
    {
        int count = placeOrder.Count(place => byPlace[place].Name == name
            && !(reopened.byPlace.TryGetValue(place, out var found) && found.Value == byPlace[place].Value));
        if (count > 0)
        {
            parts.Add($"{name} {what} ({count} {unit}{(count == 1 ? "" : "s")})");
        }
    }

    private bool IsRounded(string name) =>
        name is FastBendName or BuzzRollName or EmptyBeatTextName or EmptyChordName or ThinBarreName
        || stage3Marks.Any(mark => mark.RoundedWhat is not null && mark.Name == name);

    /// <summary>The pedal stretches (from and to) and not the kinds of the marks: an opened song has a Hold where the song has a Down.</summary>
    private void ReadPedals(Score score)
    {
        if (score.Tracks.All(track => track.Staves.All(staff => staff.Bars.All(bar => bar.SustainPedals.Count == 0))))
        {
            return;
        }

        var time = RollTimeMap.From(score);
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            foreach (var span in RollSustainPedals.SpansOf(score, (int)staff.Track.Index, (int)staff.Index, time))
            {
                string place = $"t{staff.Track.Index}.s{staff.Index}.pedal{span.Start}";
                Put(place, "sustain pedal", time.BarAt(span.Start) + 1, $"{span.Start}-{span.End}");
            }
        }
    }

    private void Put(string place, string name, int bar, string value)
    {
        // A Guitar Pro file lacks the letters XML cannot hold, so they are no loss.
        if (byPlace.TryAdd(place, new Mark(name, bar, Export.XmlLetters.ForComparing(value))))
        {
            placeOrder.Add(place);
        }
    }

    private void PutText(string place, string name, int bar, string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            Put(place, name, bar, text);
        }
    }

    private void PutFlag(string place, string name, int bar, bool on)
    {
        if (on)
        {
            Put(place, name, bar, "on");
        }
    }

    private static string Number(double value) => Math.Round(value, Decimals).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// A curve as its first point, its last point and its farthest height: alphaTab merges the points between when it finishes a
    /// song (a held height of 20:4 and 40:4 becomes one), which is no change to the curve.
    /// </summary>
    private static string Points(IList<BendPoint>? points)
    {
        if (points is null || points.Count == 0)
        {
            return "";
        }

        var first = points[0];
        var last = points[^1];
        double farthest = points.Select(point => point.Value).MaxBy(Math.Abs);
        return $"{Number(first.Offset)}:{Number(first.Value)} {Number(last.Offset)}:{Number(last.Value)} peak {Number(farthest)}";
    }

    private void ReadSong(Score score)
    {
        PutText("song.title", "title", 0, score.Title);
        PutText("song.subtitle", "subtitle", 0, score.SubTitle);
        PutText("song.artist", "artist", 0, score.Artist);
        PutText("song.album", "album", 0, score.Album);
        PutText("song.words", "words", 0, score.Words);
        PutText("song.music", "music", 0, score.Music);
        PutText("song.copyright", "copyright", 0, score.Copyright);
        PutText("song.tab", "tab author", 0, score.Tab);
        PutText("song.instructions", "instructions", 0, score.Instructions);
        PutText("song.notices", "notices", 0, score.Notices);
        foreach (var master in score.MasterBars)
        {
            int bar = (int)master.Index + 1;
            if (master.Section is { } section && (!string.IsNullOrEmpty(section.Marker) || !string.IsNullOrEmpty(section.Text)))
            {
                Put($"m{bar}.section", "section marker", bar, $"{section.Marker}/{section.Text}");
            }

            foreach (var direction in Enum.GetValues<Direction>().Where(direction => master.Directions?.Has(direction) == true))
            {
                Put($"m{bar}.direction.{direction}", "direction", bar, direction.ToString());
            }

            // Not for the last bar: alphaTab's Guitar Pro reader takes the flag off it, so every song that ends with a double line would be refused.
            if (bar < score.MasterBars.Count && SetBarlineCommand.IsDouble(master))
            {
                Put($"m{bar}.double", "double bar line", bar, "double");
            }
        }
    }

    private void ReadStaff(Staff staff, string staffKey)
    {
        PutText($"{staffKey}.tuning", "tuning name", 0, staff.StringTuning?.Name);
        foreach (var bar in staff.Bars)
        {
            int barNumber = (int)bar.Index + 1;
            foreach (var voice in bar.Voices)
            {
                bool isUnused = BarRebuild.IsUnused(voice);
                int plain = 0;
                int grace = 0;
                foreach (var beat in voice.Beats)
                {
                    string beatKey = beat.GraceType == GraceType.None ? $"b{plain++}" : $"g{grace++}";
                    string place = $"{staffKey}.r{barNumber}.v{voice.Index}.{beatKey}";
                    if (isUnused)
                    {
                        // A Guitar Pro file keeps no beat of a voice the bar does not use: a playing mark there has no note to lose, but words do get lost.
                        PutWords(beat, place, barNumber);
                    }
                    else
                    {
                        ReadBeat(beat, place, barNumber);
                    }
                }
            }
        }

        if (staff.IsPercussion)
        {
            // A drum's note head lives in the track's drum list; the writer can lose a head symbol the reader does not know.
            foreach (var piece in KitMap.Read(staff.Track))
            {
                Put($"{staffKey}.head{piece.Source}", $"note head of {piece.Name}", 0, piece.Head.ToString());
            }
        }
    }

    private void ReadBeat(Beat beat, string beatKey, int bar)
    {
        for (int index = 0; index < beat.Notes.Count; index++)
        {
            var note = beat.Notes[index];
            ReadNote(note, $"{beatKey}.{(note.IsPercussion ? $"p{index}" : $"s{note.String}")}", bar);
        }

        if (beat.GraceType != GraceType.None)
        {
            string fret = beat.Notes.Count > 0 ? Number(beat.Notes[0].Fret) : "";
            Put($"{beatKey}.grace", "grace note", bar, $"{beat.GraceType} {beat.Duration} {fret}");
        }

        PutBeatMarks(beat, beatKey, bar);
        foreach (var mark in stage3Marks)
        {
            PutText($"{beatKey}.s3.{mark.Name}", mark.Name, bar, mark.Read(beat));
        }
    }

    private void PutBeatMarks(Beat beat, string key, int bar)
    {
        // The file keeps tapping on the notes, so a rest has none to lose.
        PutFlag($"{key}.tap", "tapping", bar, beat.Tap && beat.Notes.Count > 0);
        PutFlag($"{key}.slap", "slap", bar, beat.Slap);
        PutFlag($"{key}.pop", "pop", bar, beat.Pop);
        PutText($"{key}.vibrato", "vibrato", bar, beat.Vibrato == VibratoType.None ? null : beat.Vibrato.ToString());
        PutText($"{key}.pick", "pick stroke", bar, beat.PickStroke == PickStroke.None ? null : beat.PickStroke.ToString());
        PutText($"{key}.golpe", "golpe", bar, beat.Golpe == GolpeType.None ? null : beat.Golpe.ToString());
        PutText($"{key}.rasgueado", "rasgueado", bar, beat.Rasgueado == Rasgueado.None ? null : beat.Rasgueado.ToString());
        PutText($"{key}.wah", "wah-wah", bar, beat.WahPedal == WahPedal.None ? null : beat.WahPedal.ToString());
        if (beat.BarreShape != BarreShape.None)
        {
            Put($"{key}.barre", "barre line", bar, $"{beat.BarreShape} {Number(beat.BarreFret)}");
        }

        PutText($"{key}.brush", "brush or arpeggio", bar, beat.BrushType == BrushType.None ? null : $"{beat.BrushType} {Number(beat.BrushDuration)}");
        if (beat.WhammyBarType != WhammyType.None)
        {
            Put($"{key}.whammy", "whammy bar", bar, Points(beat.WhammyBarPoints)); // not the type's name: alphaTab names a curve again on reading (Custom becomes Dip or Dive)
        }

        if (beat.TremoloPicking is { } tremolo)
        {
            bool roll = beat.Notes.Any(note => note.IsPercussion);
            Put($"{key}.tremolo", roll ? "drum roll" : "tremolo picking", bar, Number(tremolo.Marks));
            if (roll && tremolo.Style == TremoloPickingStyle.BuzzRoll)
            {
                Put($"{key}.buzz", BuzzRollName, bar, tremolo.Style.ToString());
            }
        }

        PutWords(beat, key, bar);
    }

    /// <summary>The text, lyrics and chord name of the beat.</summary>
    private void PutWords(Beat beat, string key, int bar)
    {
        PutText($"{key}.text", beat.IsEmpty ? EmptyBeatTextName : "free text", bar, beat.Text);
        if (beat.Lyrics is { } lyrics && lyrics.Any(line => !string.IsNullOrEmpty(line)))
        {
            Put($"{key}.lyrics", "lyrics", bar, string.Join("|", lyrics));
        }

        if (beat.Chord is { } chord && (beat.IsEmpty || chord.Strings.All(fret => fret < 0)))
        {
            // The writer drops the chord of an empty beat and a chord box with no fret; the name goes with it.
            PutText($"{key}.chordname", EmptyChordName, bar, chord.Name);
        }
        else if (beat.Chord is { } shown)
        {
            PutChord(shown, key, bar);
        }
    }

    private void PutChord(Chord chord, string key, int bar)
    {
        PutText($"{key}.chordname", "chord name", bar, chord.Name);
        // The writer drops a barre with fewer than two dots on its fret (an opened file can bring one), so that is named, not a lost diagram.
        var keptBarres = chord.BarreFrets.Where(barre => chord.Strings.Count(fret => fret == barre) >= ChordBox.FewestBarreDots).ToList();
        PutFlag($"{key}.thinbarre", ThinBarreName, bar, keptBarres.Count < chord.BarreFrets.Count);
        Put($"{key}.chord", "chord diagram", bar,
            $"{string.Join(" ", chord.Strings.Select(Number))} first {Number(chord.FirstFret)} barre {string.Join(" ", keptBarres.Select(Number).Distinct())} {chord.ShowName}{chord.ShowDiagram}{chord.ShowFingering}");
    }

    /// <summary>Old Guitar Pro files mark "no finger" as NoOrDead; the writer leaves it out, which is no change to the song.</summary>
    private static string? FingerText(Fingers finger) => finger is Fingers.Unknown or Fingers.NoOrDead ? null : finger.ToString();

    private void ReadNote(Note note, string key, int bar)
    {
        if (note.BendPoints is { Count: > 0 } points)
        {
            // A flat end or start and the same bend without it sound alike; a saved file is read back without it (see BendPlaceFixer).
            Put($"{key}.bend", "bend", bar, Points(BendGraph.WithoutFlatEnds([.. points], point => point.Value)));
            if (note.BendStyle == BendStyle.Fast)
            {
                Put($"{key}.bendfast", FastBendName, bar, note.BendStyle.ToString());
            }
        }

        PutText($"{key}.vibrato", "vibrato", bar, note.Vibrato == VibratoType.None ? null : note.Vibrato.ToString());
        PutText($"{key}.harmonic", "harmonic", bar, note.HarmonicType == HarmonicType.None ? null : $"{note.HarmonicType} {Number(note.HarmonicValue)}");
        // A drum note has no slide or hammer-on; old Guitar Pro files carry them on drum notes (grace notes) and alphaTab drops them on writing.
        bool pitched = !note.IsPercussion;
        PutText($"{key}.slidein", "slide", bar, pitched && note.SlideInType != SlideInType.None ? note.SlideInType.ToString() : null);
        PutText($"{key}.slideout", "slide", bar, pitched && note.SlideOutType != SlideOutType.None ? note.SlideOutType.ToString() : null);
        PutFlag($"{key}.hammer", "hammer-on or pull-off", bar, pitched && note.IsHammerPullOrigin);
        PutFlag($"{key}.palm", "palm mute", bar, note.IsPalmMute);
        PutFlag($"{key}.ring", "let ring", bar, note.IsLetRing);
        PutFlag($"{key}.dead", "dead note", bar, note.IsDead);
        PutFlag($"{key}.ghost", "ghost note", bar, note.IsGhost);
        PutFlag($"{key}.stringnumber", "circled string number", bar, note.ShowStringNumber);
        PutFlag($"{key}.lefttap", "left-hand tap", bar, note.IsLeftHandTapped);
        PutFlag($"{key}.staccato", "staccato", bar, note.IsStaccato);
        PutText($"{key}.accent", "accent", bar, note.Accentuated == AccentuationType.None ? null : note.Accentuated.ToString());
        PutText($"{key}.leftfinger", "left-hand fingering", bar, FingerText(note.LeftHandFinger));
        PutText($"{key}.rightfinger", "right-hand fingering", bar, FingerText(note.RightHandFinger));
        var sounds = note.Beat.Voice.Bar.Staff.Track.PercussionArticulations;
        int sound = (int)note.PercussionArticulation;
        if (note.IsPercussion && sound >= 0 && sound < sounds.Count)
        {
            Put($"{key}.drum", "drum sound", bar, Number(sounds[sound].OutputMidiNumber));
            PutText($"{key}.halfopen", "half-open hi-hat", bar, HiHatStates.Of(sounds[sound]) == HiHatState.HalfOpen ? "half-open" : null);
            PutFlag($"{key}.rimshot", "rim shot", bar, RimShots.IsRimShot(sounds[sound]));
        }
    }
}
