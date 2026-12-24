using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A bar that holds more music than its time signature: the roll refuses to write it again and edits the bars beside it.</summary>
public class PianoRollLongBarTests
{
    private const int Eighth = 480;
    private const int AddedPitch = 52;

    private const string Triplet = ":8 3.6{tu 3} 5.6{tu 3} 7.6{tu 3} :4 3.6 5.6 7.6 | r.1 |";
    private const string FiveQuartersBetweenGoodBars = "0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 7.6 | 5.6 5.6 5.6 5.6 |";

    private static Score Song(string bars)
    {
        string withDuration = bars.StartsWith(':') ? bars : ":4 " + bars;
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . {withDuration}");
        if (bars == Triplet)
        {
            // Three quarters of time are too little for the triplet and the three quarters, so the notes stay where they are.
            Assert.True(new TimeSignatureCommand(0, 3, 4).Apply(score).Success);
        }

        return score;
    }

    private static IList<Beat> BeatsOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats;

    private static string Refusal(int barNumber) =>
        $"Bar {barNumber} holds more music than its time signature, so its notes cannot be changed in the piano roll. "
        + "Give the bar a longer time signature, or take the extra notes out in the score first.";

    private static SelectedItem Item(Score score, int bar, int beat) =>
        new(new BeatPosition(0, 0, bar, 0, beat), (int)BeatsOf(score, bar)[beat].Notes[0].String);

    private static RollNoteChange Changed(Score score, int bar, int beat, int pitchStep, int startShift = 0)
    {
        var item = Item(score, bar, beat);
        var note = VoiceLayout.Read(score, 0, 0, 0, bar, bar).NoteOf(item)!;
        return new RollNoteChange(note.Start + startShift, note.WrittenTicks, note.SoundTicks, note.Pitch + pitchStep, item);
    }

    private static RollChangeCommand Edit(Score score, string edit, int bar)
    {
        var beats = Enumerable.Range(0, BeatsOf(score, bar).Count).Where(beat => BeatsOf(score, bar)[beat].Notes.Count > 0).ToList();
        var added = new RollNoteChange((long)score.MasterBars[bar].Start + Eighth, Eighth, Eighth, AddedPitch);
        var (removed, additions) = edit switch
        {
            "pitch" => ([Item(score, bar, 0)], [Changed(score, bar, 0, 1)]),
            "move" => ([Item(score, bar, 0)], [Changed(score, bar, 0, 0, Eighth / 4)]),
            "delete" => ([Item(score, bar, 0)], []),
            "all up" => (beats.Select(beat => Item(score, bar, beat)).ToList(), beats.Select(beat => Changed(score, bar, beat, 1)).ToList()),
            _ => (new List<SelectedItem>(), new List<RollNoteChange> { added }),
        };
        return new RollChangeCommand(0, 0, 0, removed, additions, "Test edit");
    }

    public static TheoryData<string, string> LongBarEdits()
    {
        string[] songs =
        [
            "0.6 2.6 3.6 5.6 7.6 | r.1 |",
            "0.6 2.6 3.6 5.6 7.6 | 5.6 5.6 5.6 5.6 |",
            "0.6 2.6 3.6 5.6 7.6 |",
            "0.6 2.6 3.6 5.6.2 | 5.6.4 5.6 5.6 5.6 |",
            Triplet,
        ];
        var cases = new TheoryData<string, string>();
        foreach (string song in songs)
        {
            foreach (string edit in new[] { "pitch", "move", "delete", "all up", "new note" })
            {
                cases.Add(song, edit);
            }
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(LongBarEdits))]
    public void AnEditOfABarThatIsTooLong_IsRefusedAndTheSongStays(string bars, string edit)
    {
        var score = Song(bars);
        var before = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);

        var result = history.Do(Edit(score, edit, 0));

        Assert.False(result.Success);
        Assert.Equal(Refusal(1), result.Message);
        Assert.Equal(0, history.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("pitch", 0)]
    [InlineData("move", 0)]
    [InlineData("delete", 0)]
    [InlineData("new note", 0)]
    [InlineData("pitch", 2)]
    [InlineData("move", 2)]
    [InlineData("delete", 2)]
    [InlineData("new note", 2)]
    public void AnEditBesideABarThatIsTooLong_WorksAndLeavesTheLongBarAsItIs(string edit, int bar)
    {
        var score = Song(FiveQuartersBetweenGoodBars);
        var before = EditTestHelper.SavedContent(score);
        var longBar = BeatsOf(score, 1).ToList();
        var edited = BeatsOf(score, bar).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToList();
        var history = new EditHistory(score);

        var result = history.Do(Edit(score, edit, bar));

        Assert.True(result.Success, result.Message);
        Assert.Equal([bar], result.ChangedBars);
        Assert.Equal(longBar, BeatsOf(score, 1));
        Assert.Equal([40, 42, 43, 45, 47], BeatsOf(score, 1).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue));
        if (edit != "move")
        {
            Assert.NotEqual(edited, BeatsOf(score, bar).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue));
        }

        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    /// <summary>The long bar's last note is tied into the next bar: writing that bar again would lose the tied part.</summary>
    [Fact]
    public void AnEditOfABarThatHoldsATieFromABarThatIsTooLong_IsRefused()
    {
        var score = Song("0.6 2.6 3.6 5.6 7.6 | -.6 5.6 r r |");
        var before = EditTestHelper.SavedContent(score);

        var secondBeatUp = new RollChangeCommand(0, 0, 0, [Item(score, 1, 1)], [Changed(score, 1, 1, 1)], "Test edit");
        var result = new EditHistory(score).Do(secondBeatUp);

        Assert.False(result.Success);
        Assert.Equal(Refusal(1), result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ABarThatIsTooLongOnlyByRestsAtItsEnd_CanStillBeEdited()
    {
        var score = Song("0.6 2.6 3.6 5.6 r | r.1 |");

        var result = new EditHistory(score).Do(Edit(score, "pitch", 0));

        Assert.True(result.Success, result.Message);
        Assert.Equal([41, 42, 43, 45], BeatsOf(score, 0).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue));
    }
}
