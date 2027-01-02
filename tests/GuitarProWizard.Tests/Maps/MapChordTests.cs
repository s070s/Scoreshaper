using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Maps;

/// <summary>The chord names printed above the notes are the chords of the map: read from them, and written back into them.</summary>
[Collection(AlphaTabCollection.Name)]
public class MapChordTests
{
    private const string TwoTracks = """
        \track "Guitar" 3.3.2 {ch "Am"} 3.3.2 {ch "xyz"} | 3.3.2 3.3.2 {ch "F"}
        \track "Keys" 3.3.4 {ch "Am"} 3.3.4 {ch "G7"} 3.3.2 {ch "C"} | 3.3.1 {ch "Dm"}
        """;

    private static List<(int Bar, int Tick, string Name)> ChordsOf(Score score) =>
        [.. SongMap.Read(score).Chords.Select(chord => (chord.Place.Bar, chord.Place.Tick, chord.Name))];

    private static string[] NamesOf(Score score, int track) =>
        [.. score.Tracks[track].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => beat.Chord?.Name ?? "")];

    private static EditHistory Do(Score score, IEditCommand command)
    {
        var before = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);
        var result = history.Do(command);
        Assert.True(result.Success, result.Message);
        var after = EditTestHelper.SavedContent(score);
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(after, EditTestHelper.SavedContent(score));
        return history;
    }

    [Fact]
    public void ThePrintedNames_AreTheChordsOfTheMap()
    {
        var map = SongMap.Read(TestSongs.FromAlphaTex(TwoTracks));

        Assert.Equal([(0, 0, "Am"), (0, 960, "G7"), (0, 1920, "C"), (1, 0, "Dm"), (1, 1920, "F")], map.Chords.Select(chord => (chord.Place.Bar, chord.Place.Tick, chord.Name)));
        Assert.Equal(9, map.Chords[0].Chord.Root);
        Assert.Equal("G7", map.ChordAt(new MapPlace(0, 1919))!.Name);
        Assert.Null(SongMap.Read(TestSongs.FromAlphaTex("3.3.1")).ChordAt(default));
    }

    [Fact]
    public void ANewName_GoesToEveryTrackThatShowsTheOldOne()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);

        Do(score, new SetMapChordCommand(default, "em"));

        Assert.Equal("Em", NamesOf(score, 0)[0]);
        Assert.Equal("Em", NamesOf(score, 1)[0]);
        Assert.Equal((0, 0, "Em"), ChordsOf(score)[0]);
    }

    [Fact]
    public void AChord_GoesToTheFirstTrackWithABeatThere_ElseToATextThatNamesItsBeat()
    {
        var score = TestSongs.FromAlphaTex("""\track "One" 3.3.1 \track "Two" 3.3.2 3.3.2""");

        Do(score, new SetMapChordCommand(new MapPlace(0, 1920), "Am"));
        Do(score, new SetMapChordCommand(new MapPlace(0, 960), "C"));

        Assert.Equal(["", "Am"], NamesOf(score, 1));
        Assert.Equal("C (beat 2)", score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text);
        (int, int, string)[] expected = [(0, 960, "C"), (0, 1920, "Am")];
        Assert.Equal(expected, ChordsOf(score));
        Assert.Equal(expected, ChordsOf(ScoreReader.Load(GuitarProWriter.ToBytes(score))));

        Do(score, new SetMapChordCommand(new MapPlace(0, 960), "F#m"));
        Do(score, new MoveMapChordCommand(new MapPlace(0, 960), new MapPlace(0, 1920)));
        Assert.Equal([(0, 1920, "F#m")], ChordsOf(score));
        Assert.Null(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text);
    }

    [Fact]
    public void ADrumTrack_GetsNoChordName_WhileAnotherTrackHasNotes()
    {
        var score = TestSongs.FromAlphaTex("""\track "Drums" \instrument percussion :4 36 36 36 36 \track "Bass" 3.3.1""");

        Do(score, new SetMapChordCommand(new MapPlace(0, 960), "Am"));

        Assert.Equal("Am (beat 2)", score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Text);
    }

    [Fact]
    public void AnEmptyBar_TakesAChord()
    {
        var score = TestSongs.FromAlphaTex("3.3.1 | r.1");
        var voice = score.Tracks[0].Staves[0].Bars[1].Voices[0];
        voice.Beats[0].IsEmpty = true;
        BarRules.Finish([voice.Bar]);

        Do(score, new SetMapChordCommand(new MapPlace(1, 0), "Am"));

        Assert.Equal([(1, 0, "Am")], ChordsOf(ScoreReader.Load(GuitarProWriter.ToBytes(score))));
    }

    [Fact]
    public void ADeletedChord_IsGoneFromEveryTrackThatShowsIt()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);

        Do(score, new RemoveMapChordCommand(default));

        Assert.Equal((0, 960, "G7"), ChordsOf(score)[0]);
        Assert.Equal(["", "xyz"], NamesOf(score, 0).Take(2));
    }

    [Fact]
    public void AChangeThatCannotBeMade_IsRefused()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);

        Assert.Equal("Hm is not a chord: type a name such as Am7, F#m or C/E.", new SetMapChordCommand(default, "Hm").Apply(score).Message);
        Assert.Equal("This chord starts here already.", new SetMapChordCommand(default, "Am").Apply(score).Message);
        Assert.Equal("The song has no such place.", new SetMapChordCommand(new MapPlace(7, 0), "Am").Apply(score).Message);
        Assert.Equal("No chord starts here.", new RemoveMapChordCommand(new MapPlace(1, 5)).Apply(score).Message);
        Assert.Equal("No chord starts here.", new MoveMapChordCommand(new MapPlace(1, 5), default).Apply(score).Message);
        Assert.Equal("The chord is at this place already.", new MoveMapChordCommand(default, default).Apply(score).Message);
    }

    [Fact]
    public void ANameChangedWithTheEditorsTools_IsInTheMapAtOnce()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);
        SelectedItem[] firstKeysBeat = [new SelectedItem(new BeatPosition(1, 0, 0, 0, 0), null)];

        Do(score, new SetChordNameCommand(firstKeysBeat, "Bm"));
        Assert.Equal((0, 0, "Bm"), ChordsOf(score)[0]);

        var box = ChordBox.Of(new Chord { Name = "E", FirstFret = 1, Strings = { 0, 0, 1, 2, 2, 0 } })!;
        Do(score, new SetChordBoxCommand(firstKeysBeat, box));
        Assert.Equal((0, 0, "E"), ChordsOf(score)[0]);
        Assert.Equal("E", NamesOf(score, 0)[0]);
    }

    [Fact]
    public void TheToolsThatFollowTheChords_ReadAChordKeptAsText()
    {
        var score = TestSongs.FromAlphaTex("3.3.1 | 3.3.1");
        Do(score, new SetMapChordCommand(new MapPlace(1, 1920), "Am"));
        Do(score, new SetMapChordCommand(new MapPlace(1, 960), "G"));

        var chords = BarChords.Read(score, score.Tracks[0].Staves[0], 0, 2, "", []);

        Assert.Equal([null, 7], chords.Select(chord => chord?.Root));
    }
}
