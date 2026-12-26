using AlphaTab.Model;
using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Duplicates;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Loading;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Music;

/// <summary>What makes two bars, riffs or parts "the same music": ties, playing marks, swing, grace notes and drum strikes.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SameMusicNotesTests
{
    private static Score Song(string alphaTex) => TestSongs.FromAlphaTex(alphaTex);

    private static string Bar(Score score, int bar = 0, CompareMode mode = CompareMode.Exact) =>
        string.Join(";", MusicReader.Read(score, [0], mode).Tracks[0].Bars[bar].Notes);

    private static string Key(Score score, params int[] bars)
    {
        var match = new MatchSettings { Compare = CompareMode.Exact, TransposedCopiesMatch = true };
        var tracks = Enumerable.Range(0, score.Tracks.Count).ToList();
        return PartFingerprint.MusicKey(MusicReader.Read(score, tracks, match.Compare), bars, score, match);
    }

    [Theory]
    [InlineData(CompareMode.Exact)]
    [InlineData(CompareMode.NotesAndRhythm)]
    public void TiedAndStruck_AreNotTheSameBar(CompareMode mode)
    {
        Assert.NotEqual(Bar(Song(":2 3.6 3.6 |"), 0, mode), Bar(Song(":2 3.6 -.6 |"), 0, mode));
        Assert.Equal(Bar(Song(":2 3.6 -.6 |"), 0, mode), Bar(Song(":2 3.6 -.6 |"), 0, mode));
        Assert.NotEqual(Bar(Song(":1 3.6 | 3.6 |"), 1, mode), Bar(Song(":1 3.6 | -.6 |"), 1, mode));
    }

    [Fact]
    public void NoteHeldIntoAPart_IsStruckThere_AlsoAfterLeftOutBars()
    {
        var held = Song(":1 5.5 | 0.5 | 1.5 | 3.6 | -.6 |");
        var struck = Song(":1 5.5 | 0.5 | 1.5 | 3.6 | 3.6 |");

        Assert.Equal(Key(struck, 4), Key(held, 4));
        Assert.Equal(Key(struck, 0, 1, 4), Key(held, 0, 1, 4));
        Assert.NotEqual(Key(struck, 3, 4), Key(held, 3, 4));
    }

    [Fact]
    public void EveryPlayingMark_MakesAnotherBarInExact_AndNoneInNotesAndRhythm()
    {
        Action<Beat>[] marks =
        [
            beat => { },
            beat => beat.BrushType = BrushType.BrushDown,
            beat => beat.BrushType = BrushType.BrushUp,
            beat => beat.BrushType = BrushType.ArpeggioDown,
            beat => beat.PickStroke = PickStroke.Down,
            beat => beat.Fade = FadeType.FadeIn,
            beat => beat.WahPedal = (WahPedal)1,
            beat => beat.Rasgueado = (Rasgueado)1,
            beat => beat.Golpe = GolpeType.Thumb,
            beat => beat.Crescendo = CrescendoType.Crescendo,
            beat => beat.Crescendo = CrescendoType.Decrescendo,
            beat => beat.Tap = true,
            beat => beat.Slap = true,
            beat => beat.Pop = true,
            beat => beat.Vibrato = VibratoType.Slight,
            beat => beat.Vibrato = VibratoType.Wide,
            beat => beat.TremoloPicking = new TremoloPickingEffect { Marks = 1 },
            beat => beat.TremoloPicking = new TremoloPickingEffect { Marks = 2 },
            beat => Whammy(beat, -2),
            beat => Whammy(beat, -4),
            beat => beat.Notes[0].IsLeftHandTapped = true,
            beat => beat.Notes[0].Ornament = (NoteOrnament)1,
            beat => beat.Notes[0].TrillValue = beat.Notes[0].RealValue + 2,
            beat => beat.Notes[0].TrillValue = beat.Notes[0].RealValue + 4,
            beat => Bend(beat, 2),
            beat => Bend(beat, 4),
            beat => beat.Notes[0].IsPalmMute = true,
            beat => beat.Notes[0].IsLetRing = true,
            beat => beat.Notes[0].SlideInType = SlideInType.IntoFromBelow,
            beat => beat.Notes[0].SlideOutType = SlideOutType.OutDown,
            beat => beat.Notes[0].IsHammerPullOrigin = true,
            beat => beat.Notes[0].IsGhost = true,
            beat => beat.Notes[0].Accentuated = AccentuationType.Normal,
            beat => beat.Notes[0].IsStaccato = true,
            beat => beat.Notes[0].Dynamics = DynamicValue.P,
            beat => NaturalHarmonic(beat),
        ];
        var scores = marks.Select(mark =>
        {
            // Fret 12, where a natural harmonic has the pitch of the fretted note.
            var score = Song(":1 12.6 |");
            mark(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]);
            return score;
        }).ToList();

        Assert.Equal(marks.Length, scores.Select(score => Bar(score)).Distinct().Count());
        Assert.Single(scores.Select(score => Bar(score, 0, CompareMode.NotesAndRhythm)).Distinct());
    }

    private static void NaturalHarmonic(Beat beat)
    {
        beat.Notes[0].HarmonicType = HarmonicType.Natural;
        beat.Notes[0].HarmonicValue = 12;
    }

    private static void Whammy(Beat beat, int depth)
    {
        beat.AddWhammyBarPoint(new BendPoint(0, 0));
        beat.AddWhammyBarPoint(new BendPoint(60, depth));
    }

    private static void Bend(Beat beat, int height)
    {
        beat.Notes[0].BendType = BendType.Bend;
        beat.Notes[0].AddBendPoint(new BendPoint(0, 0));
        beat.Notes[0].AddBendPoint(new BendPoint(60, height));
    }

    [Fact]
    public void SamePitchTwice_GivesTheSameList_WhicheverComesFirst()
    {
        var first = Song(":1 (5.6 0.5) |");
        var second = Song(":1 (0.5 5.6) |");
        foreach (var score in new[] { first, second })
        {
            score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes.Single(note => note.Fret == 5).IsPalmMute = true;
        }

        Assert.Equal(Bar(first), Bar(second));
    }

    [Theory]
    [InlineData(TripletFeel.Triplet8th, 8)]
    [InlineData(TripletFeel.Dotted8th, 8)]
    [InlineData(TripletFeel.Scottish8th, 8)]
    [InlineData(TripletFeel.Triplet16th, 16)]
    [InlineData(TripletFeel.Dotted16th, 16)]
    [InlineData(TripletFeel.Scottish16th, 16)]
    public void SwingSign_ChangesAPairOfItsNoteValue_AndNoOtherBar(TripletFeel feel, int value)
    {
        string pairs = $":{value} 0.6 2.6 3.6 5.6 |";

        Assert.NotEqual(Bar(Song(pairs)), Bar(Swung(pairs, feel)));
        Assert.Equal(Bar(Song(":2 0.6 2.6 |")), Bar(Swung(":2 0.6 2.6 |", feel)));
    }

    private static Score Swung(string alphaTex, TripletFeel feel)
    {
        var score = Song(alphaTex);
        foreach (var bar in score.MasterBars)
        {
            bar.TripletFeel = feel;
        }

        return score;
    }

    [Fact]
    public void SwungPair_IsTheSameAsTheWrittenTriplet_AndComparisonsSeeTheSwing()
    {
        const string Pair = ":8 0.6 2.6 :4 3.6 3.6 3.6 |";
        var swung = Swung(Pair, TripletFeel.Triplet8th);
        var twoBars = Song($"{Pair} {Pair}");
        twoBars.MasterBars[1].TripletFeel = TripletFeel.Triplet8th;
        var match = new MatchSettings { Compare = CompareMode.NotesAndRhythm };

        Assert.Equal(Bar(Song(":4 0.6{tu 3} :8 2.6{tu 3} :4 3.6 3.6 3.6 |")), Bar(swung));
        Assert.False(new PatternMatcher(MusicReader.Read(twoBars, [0], match.Compare), match).SameMusic([0], [1]));
        Assert.Equal("length or place differs", Assert.Single(SongCompare.Find(Song(Pair), swung).Differences).What);
    }

    [Fact]
    public void Compare_NamesATiedNoteAsAnotherLength()
    {
        var difference = Assert.Single(SongCompare.Find(Song(":2 3.6 3.6 |"), Song(":2 3.6 -.6 |")).Differences);

        Assert.Equal("length or place differs", difference.What);
    }

    [Fact]
    public void GraceNoteBeforeTheNextBar_DoesNotChangeTheBarBeforeIt()
    {
        const string TwoBars = ":4 0.6 2.6 3.6 5.6 | 3.6 5.6 3.6 5.6 |";
        var plain = Song($"{TwoBars} 3.6 5.6 3.6 5.6 |");
        var withGrace = Song($"{TwoBars} :8 7.6{{gr}} :4 3.6 5.6 3.6 5.6 |");

        Assert.Equal(Bar(plain, 1), Bar(withGrace, 1));
        Assert.NotEqual(Bar(plain, 2), Bar(withGrace, 2));
    }

    [Theory]
    [InlineData(CompareMode.Exact)]
    [InlineData(CompareMode.NotesAndRhythm)]
    public void NotesTiedInsideABar_AreTheOneLongNote(CompareMode mode)
    {
        Assert.Equal(Bar(Song(":2 3.6 r |"), 0, mode), Bar(Song(":4 3.6 -.6 :2 r |"), 0, mode));
        Assert.Equal(Bar(Song(":1 3.6 |"), 0, mode), Bar(Song(":4 3.6 -.6 -.6 -.6 |"), 0, mode));
        Assert.Equal(Bar(Song(":4 3.6 r r r |"), 0, mode), Bar(Swung(":8 3.6 -.6 :4 r r r |", TripletFeel.Triplet8th), 0, mode));
        Assert.Empty(SongCompare.Find(Song(":4 3.6 -.6 :2 r |"), Song(":2 3.6 r |")).Differences);
    }

    [Fact]
    public void AMarkOnTheHeldPartOfATie_StaysADifferenceInExact()
    {
        Assert.NotEqual(Bar(Song(":1 3.6 |")), Bar(Song(":2 3.6 -.6{v} |")));
    }

    [Fact]
    public void ANoteHeldOverTheBarLine_LeavesItsBarNotEmpty_AndCountsInTheSecondBarOfAPart()
    {
        var held = Song(":1 3.6 | :2 -.6 -.6 |");
        var struck = Song(":1 3.6 | :1 3.6 |");

        Assert.False(MusicReader.Read(held, [0], CompareMode.NotesAndRhythm).IsBarEmpty(1));
        Assert.NotEqual(Key(struck, 0, 1), Key(held, 0, 1));
        Assert.Equal(Key(struck, 1), Key(held, 1));
    }

    [Theory]
    [InlineData(46)]
    [InlineData(38)]
    [InlineData(49)]
    public void DrumStruckAnotherWay_IsAnotherBarInExactOnly(int sound)
    {
        string song = $"\\track \"Drums\" \\instrument percussion :1 {sound} |";
        var plain = WithStandardDrumList(Song(song));
        var other = WithStandardDrumList(Song(song));
        var drums = other.Tracks[0].PercussionArticulations.ToList();
        int index = drums.FindIndex(drum => drum.OutputMidiNumber == sound && drum.Id != sound && drum.Id != 34 && drum.Id != 40);
        Assert.True(index >= 0);
        other.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].PercussionArticulation = index;

        Assert.NotEqual(Bar(plain), Bar(other));
        Assert.Equal(Bar(plain, 0, CompareMode.NotesAndRhythm), Bar(other, 0, CompareMode.NotesAndRhythm));
    }

    [Fact]
    public void SilentTrack_DoesNotMakeAnotherPart()
    {
        const string Guitars = "\\track \"A\" :1 3.6 | \\track \"B\" :1 5.6 |";

        Assert.Equal(Key(Song(Guitars), 0), Key(Song($"{Guitars} \\track \"C\" :1 r |"), 0));
        Assert.NotEqual(Key(Song(Guitars), 0), Key(Song($"{Guitars} \\track \"C\" :1 7.6 |"), 0));
        Assert.NotEqual(Key(Song("\\track \"A\" :1 r |"), 0), Key(Song("\\track \"D\" \\instrument percussion :1 r |"), 0));
    }

    [Fact]
    public void ABarThatRepeatsASwungBar_IsReadWithThatBarsSign()
    {
        var score = Song(":8 0.6 2.6 :4 3.6 3.6 3.6 | r.1 |");
        score.MasterBars[0].TripletFeel = TripletFeel.Triplet8th;
        score.Tracks[0].Staves[0].Bars[1].SimileMark = SimileMark.Simple;

        Assert.Equal(Bar(score, 0), Bar(score, 1));
    }

    [Fact]
    public void PlainDrumHits_AreTheSameInAnOldFileAndANewOne()
    {
        byte[] sounds = [38, 46, 49, 38];
        TestBeat[] beats = sounds.Select(sound => new TestBeat { Notes = [new TestNote(1, sound)] }).ToArray();
        TestBeat[][] oldBar = [beats];
        var old = ScoreReader.Load(new OldSongBuilder { Tracks = [new TestTrack("Drums", 0x01) { Channel = 10 }] }.Build(oldBar));
        var newer = TestSongs.RoundTrip(WithStandardDrumList(Song("\\track \"Drums\" \\instrument percussion :4 38 46 49 38 |")));

        Assert.Equal(Bar(newer), Bar(old));
        Assert.Contains("38", Bar(old));
    }
}
