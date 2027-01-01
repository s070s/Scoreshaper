using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Validation;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Building;

public class ScoreBuilderTests
{
    [Theory]
    [InlineData(6, 6)]
    [InlineData(4, 3)]
    public void APart_KeepsTheSongsBarsPerLineAndHeadLines(int chosen, int written)
    {
        var source = new ScoreSource(TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 0)));
        var song = source.LoadFresh();
        song.DefaultSystemsLayout = chosen;
        song.Style = new AlphaTab.Model.ScoreStyle();
        var pool = new BarPool(source, song);

        var built = ScoreBuilder.Build(pool, [0], [0], new KeepSettings()).Score;

        Assert.Equal(written, built.DefaultSystemsLayout);
        Assert.Same(song.Style, built.Style);
        Assert.Empty(built.SystemsLayout);
    }

    private static BarPool PoolFor(string alphaTex) =>
        new(new ScoreSource(TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex))));

    private static BarPool PoolFor(Score score) => new(new ScoreSource(TestSongs.ToGuitarProBytes(score)));

    private static BarPool PoolForFrets(params int[] frets) =>
        new(new ScoreSource(TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets))));

    private const string SevenEighths = ":8 1.6 2.6 3.6 4.6 5.6 6.6 7.6";
    private const string EightEighths = ":8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6";

    // As a Guitar Pro 8 file: the groups stand at one bar and the bars behind it use them.
    private static void SetEighths(MasterBar masterBar, params double[] eighths)
    {
        var rules = new BeamingRules();
        rules.Groups.Set(Duration.Eighth, [.. eighths]);
        masterBar.BeamingRules = rules;
        masterBar.Finish(new AlphaTab.Collections.Map<string, object?>());
    }

    private static Score SevenEightSong()
    {
        var score = TestSongs.FromAlphaTex("\\title \"B\" . \\ts 7 8 " + string.Join(" | ", Enumerable.Repeat(SevenEighths, 8)) + " |");
        SetEighths(score.MasterBars[0], 2, 2, 3);
        return score;
    }

    // The eighth groups of every bar after the part is saved and opened again.
    private static List<string> EighthGroups(Score score) => ScoreReader.Load(GuitarProWriter.ToBytes(score)).MasterBars
        .Select(masterBar => BeamGroups.InForce(masterBar) is { } rules && rules.Groups.Has(Duration.Eighth)
            ? string.Join("+", rules.Groups.Get(Duration.Eighth)!)
            : "none")
        .ToList();

    [Fact]
    public void Build_APart_HoldsOnlyTheChordNamesOfItsBars()
    {
        var score = TestSongs.FromAlphaTex(":1 0.6 | 1.6 |");
        var staff = score.Tracks[0].Staves[0];
        staff.AddChord("am", new AlphaTab.Model.Chord { Name = "Am", Strings = [0, 1, 2, 2, 0, -1] });
        staff.AddChord("e", new AlphaTab.Model.Chord { Name = "E5", Strings = [-1, -1, -1, 2, 2, 0] });
        staff.Bars[0].Voices[0].Beats[0].ChordId = "am";
        staff.Bars[1].Voices[0].Beats[0].ChordId = "e";
        var source = new ScoreSource(TestSongs.ToGuitarProBytes(score));
        var pool = new BarPool(source, source.LoadFresh());

        var built = ScoreBuilder.Build(pool, [1], [0], new KeepSettings()).Score;

        var chords = built.Tracks[0].Staves[0].Chords!;
        Assert.Equal(["E5"], chords.Keys().Select(id => chords.Get(id)!.Name));
    }

    [Theory]
    [InlineData(4, 4)]
    [InlineData(0, 8)]
    public void Build_APart_KeepsTheBeamGroupsOfItsBars(int firstBar, int barCount)
    {
        var pool = PoolFor(SevenEightSong());

        var built = ScoreBuilder.Build(pool, [.. Enumerable.Range(firstBar, barCount)], [0], new KeepSettings()).Score;

        Assert.Equal(Enumerable.Repeat("2+2+3", barCount), EighthGroups(built));
    }

    [Fact]
    public void Build_BarsFromFarApart_EachKeepTheirBeamGroups()
    {
        var score = TestSongs.FromAlphaTex(string.Join(" | ", EightEighths, EightEighths, EightEighths, "\\ts 7 8 " + SevenEighths, SevenEighths) + " |");
        SetEighths(score.MasterBars[0], 2, 2, 2, 2);
        SetEighths(score.MasterBars[3], 2, 2, 3);

        var built = ScoreBuilder.Build(PoolFor(score), [1, 4], [0], new KeepSettings()).Score;

        Assert.Equal(["2+2+2+2", "2+2+3"], EighthGroups(built));
    }

    [Fact]
    public void Build_ASongWithoutBeamGroups_GetsNone()
    {
        var pool = PoolFor(string.Join(" | ", Enumerable.Repeat(EightEighths, 4)) + " |");

        var built = ScoreBuilder.Build(pool, [1, 2], [0], new KeepSettings()).Score;

        Assert.All(built.MasterBars, masterBar => Assert.Null(masterBar.BeamingRules));
        Assert.Equal(["none", "none"], EighthGroups(built));
    }

    [Fact]
    public void Cut_PiecesOfABarWithBeamGroups_GetTheUsualOnesOfTheirSignature()
    {
        var score = ScoreReader.Load(GuitarProWriter.ToBytes(SevenEightSong()));

        BeatChunker.Cut(score, 1, [0]);

        Assert.Equal(["2", "2", "3"], EighthGroups(score).Take(3));
    }

    [Fact]
    public void Build_TakesChosenBarsInOrder()
    {
        var pool = PoolForFrets(0, 2, 3, 5);

        var built = ScoreBuilder.Build(pool, [1, 3], [0], new KeepSettings()).Score;

        Assert.Equal(2, built.MasterBars.Count);
        var music = MusicReader.Read(built, [0], CompareMode.NotesAndRhythm);
        Assert.Equal(42, music.Tracks[0].Bars[0].Notes[0].Pitch);
        Assert.Equal(45, music.Tracks[0].Bars[1].Notes[0].Pitch);
    }

    [Fact]
    public void Build_SameBarTwice_UsesSecondCopy()
    {
        var pool = PoolForFrets(0, 2);

        var built = ScoreBuilder.Build(pool, [0, 1, 0, 1], [0], new KeepSettings()).Score;

        Assert.Equal(4, built.MasterBars.Count);
        Assert.Equal(16, ScoreFacts.CountNotes(built));
        Assert.Equal(2, pool.CopiesLoaded);
    }

    [Fact]
    public void Build_CarriesTempoToFirstBar()
    {
        var pool = PoolFor("\\tempo 90 . :4 0.6 0.6 0.6 0.6 | \\tempo 140 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |");

        var built = ScoreBuilder.Build(pool, [2], [0], new KeepSettings()).Score;

        Assert.Equal(140, built.MasterBars[0].TempoAutomations[0].Value);
    }

    [Fact]
    public void Build_StartsAtTheTempoInEffectAfterMidBarChanges()
    {
        // Bar 1 slows from 90 to 60 halfway; bar 3 speeds up to 150 halfway.
        var score = TestSongs.FromAlphaTex("\\tempo 90 . :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |");
        score.MasterBars[0].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 60, RatioPosition = 0.5 });
        score.MasterBars[2].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 150, RatioPosition = 0.5 });
        var pool = PoolFor(score);

        var fromBarTwo = ScoreBuilder.Build(pool, [1], [0], new KeepSettings()).Score;
        var fromBarThree = ScoreBuilder.Build(pool, [2], [0], new KeepSettings()).Score;

        Assert.Equal([(60.0, 0.0)], fromBarTwo.MasterBars[0].TempoAutomations.Select(tempo => (tempo.Value, tempo.RatioPosition)));
        Assert.Equal([(60.0, 0.0), (150.0, 0.5)], fromBarThree.MasterBars[0].TempoAutomations.Select(tempo => (tempo.Value, tempo.RatioPosition)));
    }

    [Fact]
    public void Build_CarriesInstrumentChangeToThePartStart()
    {
        // The guitar switches from program 25 to 30 on beat 3 of bar 1.
        var score = TestSongs.FromAlphaTex("\\track \"G\" \\instrument 25 :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |");
        var thirdBeat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2];
        thirdBeat.Automations.Add(new Automation { Type = AutomationType.Instrument, Value = 30 });
        var pool = PoolFor(score);

        var fromBarTwo = ScoreBuilder.Build(pool, [1, 2], [0], new KeepSettings()).Score;
        var fromBarOne = ScoreBuilder.Build(pool, [0, 2], [0], new KeepSettings()).Score;

        var firstBeat = fromBarTwo.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.Equal(30, Assert.Single(firstBeat.Automations, automation => automation.Type == AutomationType.Instrument).Value);
        var programs = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(fromBarTwo))).GetTrackChunks()
            .SelectMany(chunk => chunk.Events.OfType<ProgramChangeEvent>()).Select(change => (int)change.ProgramNumber);
        Assert.Equal(30, programs.Last());
        // Bar 3 follows bar 1 directly in time order of changes, so nothing extra is added after the gap.
        Assert.Empty(fromBarOne.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Automations);
    }

    [Fact]
    public void Build_NoteTiedPastThePartEndStopsAtTheEnd()
    {
        // Bar 2's note is tied into bar 3, which is not in the part.
        var pool = PoolFor(":1 0.6 | 3.6 | -.6 | 5.6 |");

        var built = ScoreBuilder.Build(pool, [1], [0], new KeepSettings()).Score;
        byte[] midi = MidiWriter.ToBytes(built);

        Assert.Equal("", OutputValidator.CheckMidi(midi));
        var notes = MidiFile.Read(new MemoryStream(midi)).GetNotes();
        var note = Assert.Single(notes);
        Assert.Equal(4 * BeatChunker.TicksPerQuarter, note.Length);
    }

    [Theory]
    // Bars 3 and 4 repeat bars 1 and 2. The third bar of each part is bar 3 of the song.
    [InlineData(new[] { 0, 1, 2 }, SimileMark.None, 1)]
    [InlineData(new[] { 0, 1, 2, 3 }, SimileMark.FirstOfDouble, 0)]
    [InlineData(new[] { 0, 1, 2, 4 }, SimileMark.None, 1)]
    public void Build_PartWithOnlyTheFirstBarOfATwoBarRepeatSign_WritesItOut(int[] bars, SimileMark mark, int writtenOut)
    {
        var score = TestSongs.FromAlphaTex(":1 0.6 | 3.6 | r | r | 5.6 |");
        score.Tracks[0].Staves[0].Bars[2].SimileMark = SimileMark.FirstOfDouble;
        score.Tracks[0].Staves[0].Bars[3].SimileMark = SimileMark.SecondOfDouble;

        var built = ScoreBuilder.Build(PoolFor(score), bars, [0], new KeepSettings());

        var third = built.Score.Tracks[0].Staves[0].Bars[2];
        Assert.Equal(mark, third.SimileMark);
        Assert.Equal(writtenOut, built.NotesWrittenOut);
        if (mark == SimileMark.None)
        {
            Assert.Equal(40, third.Voices[0].Beats[0].Notes[0].RealValue);
        }
    }

    [Fact]
    public void Build_PartStartingOnRepeatBarMark_WritesTheRepeatedBarOut()
    {
        // Bar 2 is empty and marked "repeat the previous bar".
        var score = TestSongs.FromAlphaTex(":1 0.6 | r | 3.6 |");
        score.Tracks[0].Staves[0].Bars[1].SimileMark = SimileMark.Simple;
        var pool = PoolFor(score);

        var startsOnMark = ScoreBuilder.Build(pool, [1, 2], [0], new KeepSettings());
        var keepsBarBefore = ScoreBuilder.Build(pool, [0, 1, 2], [0], new KeepSettings());

        var writtenOut = startsOnMark.Score.Tracks[0].Staves[0].Bars[0];
        Assert.Equal(SimileMark.None, writtenOut.SimileMark);
        Assert.Equal(40, writtenOut.Voices[0].Beats[0].Notes[0].RealValue);
        Assert.Equal(1, startsOnMark.NotesWrittenOut);
        Assert.Equal(2, MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(startsOnMark.Score))).GetNotes().Count);
        Assert.Equal(SimileMark.Simple, keepsBarBefore.Score.Tracks[0].Staves[0].Bars[1].SimileMark);
        Assert.Equal(0, keepsBarBefore.NotesWrittenOut);
    }

    [Fact]
    public async Task Build_PartStartingOnTwoBarRepeatMarks_Finishes()
    {
        // Bars 3-6 repeat bars 1-2 with two-bar marks. A part from bar 4 gets the voices of bar 2 (it plays bar 2) and then of
        // bar 1 (bar 5 plays bar 3, which plays bar 1), so the first bar's old link back to bar 1 pointed forward into the part:
        // the rests made a loop and alphaTab's finish step never ended (seen on a real 16-bar part).
        var score = TestSongs.FromAlphaTex(":4 r r r r | r r r r | r r r r | r r r r | r r r r | r r r r | 0.6 0.6 0.6 0.6 |");
        var bars = score.Tracks[0].Staves[0].Bars;
        bars[2].SimileMark = SimileMark.FirstOfDouble;
        bars[3].SimileMark = SimileMark.SecondOfDouble;
        bars[4].SimileMark = SimileMark.FirstOfDouble;
        bars[5].SimileMark = SimileMark.SecondOfDouble;
        var pool = PoolFor(score);

        var building = Task.Run(() => ScoreBuilder.Build(pool, [3, 4, 5, 6], [0], new KeepSettings()));

        var firstDone = await Task.WhenAny(building, Task.Delay(TimeSpan.FromSeconds(30)));
        Assert.True(firstDone == building, "building the part did not finish");
        var part = (await building).Score;
        Assert.Equal(4, part.MasterBars.Count);
        Assert.Equal(4, ScoreFacts.CountNotes(part));
        Assert.All(part.Tracks[0].Staves[0].Bars, bar => Assert.Equal(SimileMark.None, bar.SimileMark));
    }

    [Fact]
    public void Build_BeatsLinkOnlyToBeatsOfThePart()
    {
        // A bar moved from the song still points to its old neighbours; a finished part must only point inside itself.
        var pool = PoolForFrets(0, 2, 3, 5);

        var part = ScoreBuilder.Build(pool, [1, 2], [0], new KeepSettings()).Score;

        var beats = ScoreFacts.AllBeats(part).ToList();
        Assert.All(beats, beat => Assert.True(beat.PreviousBeat == null || beats.Contains(beat.PreviousBeat), "a beat points back outside the part"));
        Assert.All(beats, beat => Assert.True(beat.NextBeat == null || beats.Contains(beat.NextBeat), "a beat points on outside the part"));
        Assert.Same(beats[3], beats[4].PreviousBeat);
        Assert.Same(beats[4], beats[3].NextBeat);
    }

    [Fact]
    public void Build_TieAndHammerAcrossABarInsideThePart_Stay()
    {
        // Bar 1 ends with a hammer-on into bar 2; bar 2 ends with a note tied into bar 3.
        var pool = PoolFor(":4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 3.6{h} | 5.6 0.6 0.6 7.6 | -.6 0.6 0.6 0.6 |");

        var hammerBars = ScoreBuilder.Build(pool, [1, 2], [0], new KeepSettings()).Score.Tracks[0].Staves[0].Bars;
        var hammerStart = hammerBars[0].Voices[0].Beats[^1].Notes[0];
        Assert.True(hammerStart.IsHammerPullOrigin);
        Assert.Same(hammerBars[1].Voices[0].Beats[0].Notes[0], hammerStart.HammerPullDestination);

        var tieBars = ScoreBuilder.Build(pool, [2, 3], [0], new KeepSettings()).Score.Tracks[0].Staves[0].Bars;
        var tied = tieBars[1].Voices[0].Beats[0].Notes[0];
        Assert.True(tied.IsTieDestination);
        Assert.Same(tieBars[0].Voices[0].Beats[^1].Notes[0], tied.TieOrigin);
    }

    [Fact]
    public void Build_WrittenOutRepeat_TieAfterTheRepeatComesFromTheSecondPass()
    {
        // Bars 2-4 repeat once; bar 4's last note is tied into bar 5, which follows the second pass.
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | \\rc 2 4.6 4.6 4.6 5.6 | -.6 7.6 7.6 7.6 |");

        var bars = ScoreBuilder.Build(pool, [0, 1, 2, 3, 1, 2, 3, 4], [0], new KeepSettings(), removeRepeatSigns: true)
            .Score.Tracks[0].Staves[0].Bars;

        var tied = bars[7].Voices[0].Beats[0].Notes[0];
        Assert.True(tied.IsTieDestination);
        Assert.Same(bars[6].Voices[0].Beats[^1].Notes[0], tied.TieOrigin);
        Assert.Null(bars[3].Voices[0].Beats[^1].Notes[0].TieDestination);
    }

    [Fact]
    public void Build_TieOnALaterBeatAfterAGap_IsDropped()
    {
        // Beat 2 of bar 3 is tied to bar 2's note on string 6; bar 2 is left out, and bar 1 has another fret there.
        var pool = PoolFor(":4 5.6 5.6 5.6 5.6 | 7.6 7.6 7.6 7.6 | 0.1 -.6 0.1 0.1 |");

        var bars = ScoreBuilder.Build(pool, [0, 2], [0], new KeepSettings()).Score.Tracks[0].Staves[0].Bars;

        var note = bars[1].Voices[0].Beats[1].Notes[0];
        Assert.False(note.IsTieDestination);
        Assert.Equal(7, note.Fret);
    }

    [Fact]
    public void Build_WrittenOutRepeatBar_TieWithoutItsNoteInTheBar_IsDropped()
    {
        // Bar 3 repeats bar 2, whose beat 2 is tied to bar 1's note. Written out after bar 1, that tie would hold bar 1's
        // note, which the song does not play there.
        var score = TestSongs.FromAlphaTex(":4 7.6 7.6 7.6 7.6 | 0.1 -.6 0.1 0.1 | r r r r |");
        score.Tracks[0].Staves[0].Bars[2].SimileMark = SimileMark.Simple;
        var pool = PoolFor(score);

        var bars = ScoreBuilder.Build(pool, [0, 2], [0], new KeepSettings()).Score.Tracks[0].Staves[0].Bars;

        var note = bars[1].Voices[0].Beats[1].Notes[0];
        Assert.False(note.IsTieDestination);
        Assert.Equal(7, note.Fret);
    }

    /// <summary>
    /// alphaTab gives a tied note the fret of the note it finds as its origin, so a wrong origin would change a pitch.
    /// parts: the bar lists built one after another from one pool (";" between parts), so parts share bars.
    /// </summary>
    [Theory]
    [InlineData(":1 0.6 | 3.6 | -.6 | 5.6 |", "1;1,2;0,2;2,3", false)]
    [InlineData(":4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 3.6{h} | 5.6 0.6 0.6 7.6 | -.6 0.6 0.6 0.6 |", "1,2;2,3;0,3;3", false)]
    [InlineData(". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | \\rc 2 4.6 4.6 4.6 5.6 | -.6 7.6 7.6 7.6 |", "0,1,2,3,1,2,3,4", true)]
    [InlineData(". :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 5.6 | -.6 7.6 7.6 7.6 |", "0,1,2;2,3;3", false)]
    [InlineData(":4 5.6 5.6 5.6 5.6 | 7.6 7.6 7.6 7.6 | 0.1 -.6 0.1 0.1 |", "0,2;0,1,2;2", false)]
    [InlineData(":4 (0.6 2.5) (-.6 -.5) 3.6 -.6 | (-.6 4.5) 0.6 -.6 0.6 |", "0,1;1;0;1,0,1", false)]
    [InlineData("\\title \"T\" . :4 3.3{b (0 4)} -.3 r r | -.3 r r r |", "0;1;0,1", false)]
    public void Build_TiedNotes_KeepTheSongsFrets(string alphaTex, string parts, bool removeRepeatSigns)
    {
        var song = TestSongs.FromAlphaTex(alphaTex).Tracks[0].Staves[0].Bars;
        var pool = PoolFor(alphaTex);

        foreach (var bars in parts.Split(';').Select(part => part.Split(',').Select(int.Parse).ToList()))
        {
            var built = ScoreBuilder.Build(pool, bars, [0], new KeepSettings(), removeRepeatSigns).Score.Tracks[0].Staves[0].Bars;
            for (int position = 0; position < bars.Count; position++)
            {
                var expected = song[bars[position]].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (note.String, note.Fret));
                var actual = built[position].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (note.String, note.Fret));
                Assert.Equal(expected, actual);
            }
        }
    }

    [Fact]
    public void CarryChords_BarFromAnotherLoad_BringsItsChordAlong()
    {
        // Each load of a Guitar Pro 3-5 song names its chords anew, so a bar from a later load uses unknown ids.
        var laterLoad = TestSongs.FromAlphaTex(":1 0.6 |");
        var fromStaff = laterLoad.Tracks[0].Staves[0];
        fromStaff.AddChord("later-id", new AlphaTab.Model.Chord { Name = "E5", Strings = [-1, -1, -1, 2, 2, 0] });
        var bar = fromStaff.Bars[0];
        bar.Voices[0].Beats[0].ChordId = "later-id";
        var partStaff = TestSongs.FromAlphaTex(":1 0.6 |").Tracks[0].Staves[0];

        ScoreFacts.CarryChords(bar, fromStaff, partStaff);

        Assert.Equal("E5", partStaff.Chords?.Get("later-id")?.Name);
    }

    [Fact]
    public void MusicReader_RepeatBarMark_ReadsAsTheRepeatedBar()
    {
        var score = TestSongs.FromAlphaTex(":1 0.6 | r | 3.6 |");
        score.Tracks[0].Staves[0].Bars[1].SimileMark = SimileMark.Simple;

        var bars = MusicReader.Read(score, [0], CompareMode.NotesAndRhythm).Tracks[0].Bars;

        Assert.Equal(40, Assert.Single(bars[1].Notes).Pitch);
    }

    [Fact]
    public void Build_SlurFromTheLastBeat_IsRemoved()
    {
        var score = TestSongs.FromAlphaTex(":4 0.6 2.6 3.6 5.6 | 7.6 5.6 3.6 2.6 |");
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].IsLegatoOrigin = true;
        var pool = PoolFor(score);

        var endsOnSlur = ScoreBuilder.Build(pool, [0], [0], new KeepSettings()).Score;
        var slurInside = ScoreBuilder.Build(pool, [0, 1], [0], new KeepSettings()).Score;

        Assert.False(endsOnSlur.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].IsLegatoOrigin);
        Assert.True(slurInside.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].IsLegatoOrigin);
    }

    [Fact]
    public void Build_OutputReopensAndMidiHasHeader()
    {
        var pool = PoolForFrets(0, 2, 3, 5);
        var built = ScoreBuilder.Build(pool, [0, 1, 2, 3], [0], new KeepSettings()).Score;

        byte[] guitarPro = GuitarProWriter.ToBytes(built);
        byte[] midi = MidiWriter.ToBytes(built);

        Assert.Equal("", OutputValidator.CheckGuitarPro(guitarPro, new ExpectedContent(4, 1, 16)));
        Assert.Equal("", OutputValidator.CheckMidi(midi));
    }

    [Fact]
    public void Build_ClearsTiesAcrossGap()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 2.6{-} 2.6 2.6 2.6 |");

        var built = ScoreBuilder.Build(pool, [0, 2], [0], new KeepSettings()).Score;

        var firstNote = built.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];
        Assert.False(firstNote.IsTieDestination);
    }

    [Fact]
    public void Build_RemovesRepeatEndWhoseStartIsMissing()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 | 5.6 5.6 5.6 5.6 |");

        var result = ScoreBuilder.Build(pool, [2, 3], [0], new KeepSettings());

        Assert.Equal(0, result.Score.MasterBars[0].RepeatCount);
        Assert.NotEmpty(result.Warnings);
        Assert.Equal("", OutputValidator.CheckRepeats(result.Score));
    }

    [Fact]
    public void Build_KeepsCompleteRepeat()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 |");

        var result = ScoreBuilder.Build(pool, [1, 2], [0], new KeepSettings());

        Assert.True(result.Score.MasterBars[0].IsRepeatStart);
        Assert.Equal(2, result.Score.MasterBars[1].RepeatCount);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Build_KeepsASecondRepeatWithoutStartSign()
    {
        // |: 1 2 :| 3 4 :| 5 — the second repeat starts after the first one, so a part with bars 3-4 keeps it.
        var pool = PoolFor(". :1 0.6 | \\rc 2 2.6 | 3.6 | \\rc 2 5.6 | 7.6 |");

        var result = ScoreBuilder.Build(pool, [2, 3], [0], new KeepSettings());

        Assert.Empty(result.Warnings);
        Assert.True(result.Score.MasterBars[1].IsRepeatEnd);
        Assert.Equal("", OutputValidator.CheckRepeats(result.Score));
    }

    [Fact]
    public void ExpandOrder_FollowsRepeatsAndEndings()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | \\ae 1 \\rc 2 3.6 3.6 3.6 3.6 | \\ae 2 5.6 5.6 5.6 5.6 | 7.6 7.6 7.6 7.6 |");

        var order = RepeatWriter.ExpandOrder(pool.BarInfos);

        Assert.Equal([0, 1, 2, 1, 3, 4], order);
    }

    [Fact]
    public void ExpandOrder_FollowsThreeEndings()
    {
        var pool = PoolFor(". :1 0.6 | \\ro 2.6 | \\ae 1 \\rc 3 3.6 | \\ae 2 \\rc 3 5.6 | \\ae 3 7.6 | 8.6 | \\rc 2 10.6 |");

        var order = RepeatWriter.ExpandOrder(pool.BarInfos);

        // Bar 6 repeats from bar 5, the first bar after the last ending.
        Assert.Equal([0, 1, 2, 1, 3, 1, 4, 5, 6, 5, 6], order);
    }

    [Fact]
    public void ExpandOrder_EndingsWithoutOwnSignsAndOverTwoBars()
    {
        // Ending 1 has no repeat sign of its own; ending 2 has the sign (3 passes); ending 3 follows.
        // Then a second repeat whose ending 1 lasts two bars (only its first bar is marked).
        var pool = PoolFor(". :1 0.6 | \\ro 2.6 | \\ae 1 3.6 | \\ae 2 \\rc 3 5.6 | \\ae 3 7.6 | \\ro 8.6 | \\ae 1 10.6 | \\rc 2 12.6 | \\ae 2 14.6 | 15.6 |");

        var order = RepeatWriter.ExpandOrder(pool.BarInfos);

        Assert.Equal([0, 1, 2, 1, 3, 1, 4, 5, 6, 7, 5, 8, 9], order);
    }

    [Fact]
    public void WriteOut_MakesPlainBars()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 |");

        var song = RepeatWriter.WriteOut(pool);
        var score = song.Source.LoadFresh();

        Assert.Equal([0, 1, 2, 1, 2], song.OriginalBars);
        Assert.Equal(5, score.MasterBars.Count);
        Assert.DoesNotContain(score.MasterBars, masterBar => masterBar.IsRepeatStart || masterBar.RepeatCount > 0);
    }

    [Fact]
    public void Build_DropsSectionMarkersWhenOff()
    {
        var pool = PoolFor(". \\section \"Intro\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 |");

        var built = ScoreBuilder.Build(pool, [0, 1], [0], new KeepSettings { SectionMarkers = false }).Score;

        Assert.Null(built.MasterBars[0].Section);
    }

    [Fact]
    public void Build_MovesMarkerFromRemovedBar()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | \\section \"Verse\" 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |");

        var built = ScoreBuilder.Build(pool, [0, 2], [0], new KeepSettings()).Score;

        Assert.Equal("Verse", built.MasterBars[1].Section?.Text);
    }

    private static string Played(Score score)
    {
        MidiWriter.ToBytes(score, out var played);
        return string.Join(" ", played.Select(bar => bar.Bar.Index + 1));
    }

    /// <summary>The repeat signs and endings of every bar: "[" = start, "]2" = end played twice, "e1" = ending mask.</summary>
    private static string Signs(Score score) => string.Join(" ", score.MasterBars.Select(masterBar =>
        (masterBar.IsRepeatStart ? "[" : "") + (masterBar.Index + 1)
        + (masterBar.RepeatCount > 0 ? $"]{masterBar.RepeatCount}" : "")
        + (masterBar.AlternateEndings > 0 ? $"e{masterBar.AlternateEndings}" : "")));

    /// <summary>Start and pitch of every note, in the order the song plays them.</summary>
    private static List<(long Time, int Pitch)> PlayedNotes(Score score) =>
        MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes()
            .Select(note => (note.Time, (int)note.NoteNumber)).ToList();

    [Theory]
    [InlineData("\\ro :1 0.6 | \\ro \\rc 2 1.6 | \\rc 2 2.6 | 3.6 |")]
    [InlineData("\\ro :1 0.6 | \\ro 1.6 | \\ae 1 \\rc 2 2.6 | \\ae 2 3.6 | \\rc 2 4.6 | 5.6 |")]
    [InlineData("\\ro :1 0.6 | \\ro \\rc 2 1.6 | \\rc 2 2.6 | \\rc 2 3.6 | 4.6 |")]
    public void Build_WholeSongWithRepeatsInside_KeepsEverySign(string alphaTex)
    {
        var song = TestSongs.FromAlphaTex(alphaTex);
        var pool = PoolFor(alphaTex);

        var result = ScoreBuilder.Build(pool, Enumerable.Range(0, pool.BarCount).ToList(), [0], new KeepSettings());

        Assert.Empty(result.Warnings);
        Assert.Equal(Signs(song), Signs(result.Score));
        Assert.Equal(PlayedNotes(song), PlayedNotes(result.Score));
    }

    [Fact]
    public void Build_PartWithOnlyTheInnerRepeat_KeepsIt()
    {
        var pool = PoolFor("\\ro :1 0.6 | \\ro 1.6 | \\ae 1 \\rc 2 2.6 | \\ae 2 3.6 | \\rc 2 4.6 | 5.6 |");

        var result = ScoreBuilder.Build(pool, [1, 2, 3], [0], new KeepSettings());

        Assert.Empty(result.Warnings);
        Assert.Equal("1 2 1 3", Played(result.Score));
    }

    [Fact]
    public void Build_PartInsideTheOuterRepeat_LosesOnlyTheOuterEnd()
    {
        var pool = PoolFor("\\ro :1 0.6 | \\ro \\rc 2 1.6 | \\rc 2 2.6 | 3.6 |");

        var result = ScoreBuilder.Build(pool, [1, 2, 3], [0], new KeepSettings());

        Assert.Equal("[1]2 2 3", Signs(result.Score));
        Assert.Equal([InformationNote.RepeatCut], result.Warnings);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Build_PartCutInsideARepeatWithEndings_HasNoSignAndSaysSo(int firstBar)
    {
        // Bars 3-5 are the second ending, with its repeat sign on bar 5.
        var pool = PoolFor("\\ro :1 0.6 | \\ae 1 \\rc 2 1.6 | \\ae 2 2.6 | 3.6 | \\rc 2 4.6 | \\ae 3 5.6 |");

        var result = ScoreBuilder.Build(pool, Enumerable.Range(firstBar + 1, 5 - firstBar).ToList(), [0], new KeepSettings());

        Assert.DoesNotContain(result.Score.MasterBars, masterBar => masterBar.IsRepeatStart || masterBar.RepeatCount > 0 || masterBar.AlternateEndings != 0);
        Assert.Equal([InformationNote.RepeatCut], result.Warnings);
    }

    [Fact]
    public void Build_SecondRepeatWithoutStartSign_GetsOneWhereItBegins()
    {
        // 32 bars with repeat ends on bars 24 and 32 and no start sign: the second repeat is bars 25-32.
        var score = TestSongs.FromBarFrets(Enumerable.Range(0, 32).Select(bar => bar % 12).ToArray());
        score.MasterBars[23].RepeatCount = 2;
        score.MasterBars[31].RepeatCount = 2;
        var pool = PoolFor(score);

        var part = ScoreBuilder.Build(pool, Enumerable.Range(16, 16).ToList(), [0], new KeepSettings());
        var whole = ScoreBuilder.Build(pool, Enumerable.Range(0, 32).ToList(), [0], new KeepSettings());

        Assert.Equal([8], part.Score.MasterBars.Where(masterBar => masterBar.IsRepeatStart).Select(masterBar => (int)masterBar.Index));
        Assert.Equal(string.Join(" ", Enumerable.Range(1, 16).Concat(Enumerable.Range(9, 8))), Played(part.Score));
        Assert.Equal([InformationNote.RepeatCut], part.Warnings);
        Assert.DoesNotContain(whole.Score.MasterBars, masterBar => masterBar.IsRepeatStart);
        Assert.Empty(whole.Warnings);
    }

    [Fact]
    public void Build_LaterEndGoesBackToTheSignedStart()
    {
        var pool = PoolFor("\\ro :1 0.6 | \\rc 2 1.6 | 2.6 | \\rc 2 3.6 | 4.6 | 5.6 | 6.6 | 7.6 |");

        var withStart = ScoreBuilder.Build(pool, [0, 1, 2, 3, 4], [0], new KeepSettings());
        var withoutStart = ScoreBuilder.Build(pool, [1, 2, 3, 4], [0], new KeepSettings());

        Assert.Equal("[1 2]2 3 4]2 5", Signs(withStart.Score));
        Assert.Equal("1 2 1 2 3 4 1 2 1 2 3 4 5", Played(withStart.Score));
        Assert.Empty(withStart.Warnings);
        Assert.Equal("1 2 3 4", Signs(withoutStart.Score));
        Assert.Equal([InformationNote.RepeatCut], withoutStart.Warnings);
    }

    [Fact]
    public void Build_StartTheSongNeverCloses_GoesWithoutANote()
    {
        var pool = PoolFor("\\ro :1 0.6 | 1.6 |");

        var result = ScoreBuilder.Build(pool, [0, 1], [0], new KeepSettings());

        Assert.Equal("1 2", Signs(result.Score));
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Build_BarsLeftOutInsideARepeat_SaysSoOnce()
    {
        var pool = PoolFor("\\ro :1 0.6 | 1.6 | \\rc 2 2.6 |");

        var result = ScoreBuilder.Build(pool, [0, 2], [0], new KeepSettings());

        Assert.Equal("1 2", Signs(result.Score));
        Assert.Equal([InformationNote.RepeatBarsLeftOut], result.Warnings);
    }

    [Fact]
    public void RepeatNotes_AreNothingToCheck()
    {
        Assert.Equal(DoneKind.Plain, UnchangedNote.KindOf([InformationNote.RepeatCut], somethingChanged: false, partCount: 1));
        Assert.Equal(DoneKind.Plain, UnchangedNote.KindOf([InformationNote.RepeatBarsLeftOut], somethingChanged: true, partCount: 3));
        Assert.Equal(DoneKind.Check, UnchangedNote.KindOf([InformationNote.RepeatCut, "A real warning."], somethingChanged: false, partCount: 1));
    }

    /// <summary>A quarter-note pickup and two full bars.</summary>
    private static Score PickupSong(string pickup = ":4 3.6")
    {
        var score = TestSongs.FromAlphaTex(pickup + " | :4 5.6 5.6 5.6 5.6 | 7.6 7.6 7.6 7.6 |");
        score.MasterBars[0].IsAnacrusis = true;
        return score;
    }

    [Fact]
    public void Build_PickupThatComesAgain_KeepsItsLength()
    {
        var result = ScoreBuilder.Build(PoolFor(PickupSong()), [0, 1, 0, 1], [0], new KeepSettings());

        var again = result.Score.MasterBars[2];
        Assert.False(again.IsAnacrusis);
        Assert.Equal((1, 4), ((int)again.TimeSignatureNumerator, (int)again.TimeSignatureDenominator));
        Assert.Equal([0L, 960, 1920, 2880, 3840, 4800, 5760, 6720, 7680, 8640], PlayedNotes(result.Score).Select(note => note.Time));
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void WriteOut_RepeatBackToThePickup_IsAsLongAsThePlayedSong()
    {
        var score = PickupSong();
        score.MasterBars[1].RepeatCount = 2;

        var written = RepeatWriter.WriteOut(PoolFor(score));

        Assert.Equal([0, 1, 0, 1, 2], written.OriginalBars);
        Assert.Equal(PlayedNotes(TestSongs.RoundTrip(score)), PlayedNotes(written.Score));
    }

    [Fact]
    public void Build_PickupNoTimeSignatureCanShow_StaysFullAndSaysSoOnce()
    {
        var pool = PoolFor(PickupSong(":8 3.6{tu 3}"));

        var result = ScoreBuilder.Build(pool, [0, 1, 0, 1, 0], [0], new KeepSettings());

        Assert.Equal(4, (int)result.Score.MasterBars[2].TimeSignatureNumerator);
        Assert.Contains("pickup bar", Assert.Single(result.Warnings));
    }

    [Fact]
    public void WriteOut_OfASongWithoutFileBytes_CopiesTheWholeSongForTheSecondPass()
    {
        // A converted or repaired song has no bytes yet: its copy must be made before bars are moved out of it.
        var score = TestSongs.FromAlphaTex(":1 0.6 | \\rc 2 1.6 | 2.6 |");
        var pool = new BarPool(ScoreSource.SnapshotOf(score), score);
        var expected = PlayedNotes(TestSongs.FromAlphaTex(":1 0.6 | \\rc 2 1.6 | 2.6 |"));

        var written = RepeatWriter.WriteOut(pool);

        Assert.Equal(expected, PlayedNotes(written.Score));
    }

    /// <summary>Two tracks of an old song can each set a tempo at the same place of bar 2; the second one counts.</summary>
    private static Score TwoTemposInBarTwo(double place)
    {
        var score = TestSongs.FromAlphaTex("\\tempo 90 . :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 5.6 5.6 5.6 5.6 |");
        foreach (double tempo in new double[] { 140, 147 })
        {
            score.MasterBars[1].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = place });
        }

        return score;
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    public void Build_OfTwoTempoMarksAtOnePlace_CarriesTheSecond(double place)
    {
        var pool = PoolFor(TwoTemposInBarTwo(place));

        var fromBarThree = ScoreBuilder.Build(pool, [2], [0], new KeepSettings()).Score;
        var withBarTwoLeftOut = ScoreBuilder.Build(pool, [0, 2], [0], new KeepSettings()).Score;

        Assert.Equal(147, Assert.Single(fromBarThree.MasterBars[0].TempoAutomations).Value);
        Assert.Equal(147, Assert.Single(withBarTwoLeftOut.MasterBars[1].TempoAutomations).Value);
    }

    [Fact]
    public void PrintedBars_AfterTwoTempoMarksAtOnePlace_StartAtTheSecond()
    {
        var printed = ScoreReader.Load(GuitarProWizard.Core.Editing.SongParts.PrintableBytes(TwoTemposInBarTwo(0), null, (3, 4)));

        Assert.Equal(147, Assert.Single(printed.MasterBars[0].TempoAutomations).Value);
    }

    [Fact]
    public void ANewGuitarProSong_KeepsBothTempoMarksOfOnePlace()
    {
        var opened = ScoreReader.Load(TestSongs.ToGuitarProBytes(TwoTemposInBarTwo(0)));

        Assert.Equal([140.0, 147.0], opened.MasterBars[1].TempoAutomations.Select(mark => mark.Value));
    }
}
