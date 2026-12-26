using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-MARK-SLUR: a slur over the selected notes of a voice is kept by a Guitar Pro save and undone by undo; the line again takes it off; its ends are notes and
/// follow a tied end; a deleted end note moves the slur end to the nearest note and undo puts it back.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3SlurTests
{
    private const string TwoVoices =
        "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\voice :4 7.5 7.5 7.5 7.5 | r.1 |";

    private const string WithTie = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 -.6 | 5.6 6.6 7.6 8.6 |";

    private static Beat BeatOf(Score score, int bar, int voice, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    /// <summary>"s" for a beat that starts a slur to the next beat, "-" for the others, over the beats of voice 1.</summary>
    private static string Marks(Score score) => string.Join("", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => beat.IsLegatoOrigin ? "s" : "-"));

    [Fact]
    public void ASlur_RunsFromTheFirstToTheLastSelectedNote_IsKeptByASave_AndUndone()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var before = EditTestHelper.SavedContent(score);
        var command = new SlurCommand([Item(0, 0, 1), Item(1, 0, 1)], false);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("-ssss---", Marks(score));
        Assert.Equal("-ssss---", Marks(TestSongs.RoundTrip(score)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal("--------", Marks(score));
    }

    [Fact]
    public void OneSelectedNote_IsRefusedWithAPlainSentence()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        var result = new SlurCommand([Item(0, 0, 1)], false).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("A slur needs at least two selected notes.", result.Message);
        Assert.Equal("--------", Marks(score));
    }

    [Fact]
    public void ASecondVoice_GetsItsOwnSlur_AndTheFirstVoiceIsLeftAlone()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        Assert.True(new SlurCommand([Item(0, 1, 0), Item(0, 1, 2)], false).Apply(score).Success);

        Assert.Equal("--------", Marks(score));
        Assert.Equal("ss--", string.Join("", score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats.Select(beat => beat.IsLegatoOrigin ? "s" : "-")));
    }

    [Fact]
    public void ASlurOverTiedNotes_JoinsTheWholeTie()
    {
        var score = TestSongs.FromAlphaTex(WithTie);

        // The slur is asked for from the first note to the third; the third note is tied to the fourth, so the slur goes on to the fourth, and the first note of bar 2 stays out.
        Assert.True(new SlurCommand([Item(0, 0, 0), Item(0, 0, 2)], false).Apply(score).Success);
        Assert.Equal("sss-----", Marks(score));

        // The slur is asked for from the tied note on: it starts at the note that starts the tie.
        var second = TestSongs.FromAlphaTex(WithTie);
        Assert.True(new SlurCommand([Item(0, 0, 3), Item(1, 0, 1)], false).Apply(second).Success);
        Assert.Equal("--sss---", Marks(second));
    }

    [Fact]
    public void TheSameLine_TakesTheSlurOff_AndTheLineIsOnTheMarksMenu()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 2));
        var slur = EditorTools.Registry.ForId("slur")!;

        Assert.True(slur.Run(screen, ToolValues.Defaults([])).Success);
        Assert.Equal("ss------", Marks(screen.Score));
        Assert.Equal("Undo Add slur", screen.History.UndoText);
        Assert.True(slur.Run(screen, ToolValues.Defaults([])).Success);
        Assert.Equal("--------", Marks(screen.Score));
        Assert.Equal("Undo Remove slur", screen.History.UndoText);
        Assert.Contains("slur", TechniqueMenu.Groups.Single(group => group.Title == "Marks").ToolIds);
    }

    [Fact]
    public void ASlur_ShowsInTheHoverTip_AndIsKeptByTheSaveCheck()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new SlurCommand([Item(0, 0, 0), Item(0, 0, 2)], false).Apply(score).Success);
        var written = Stage2Marks.Read(score);

        Assert.Equal("", written.LostSentence(Stage2Marks.Read(TestSongs.RoundTrip(score))));
        Assert.Equal("Slur: to the next note", Stage3Marks.TipFor(BeatOf(score, 0, 0, 0)));
        Assert.Equal("", Stage3Marks.TipFor(BeatOf(score, 0, 0, 2)));
    }

    [Theory]
    [InlineData(0, "-ss-----")] // the first note of the slur goes: the slur starts at the next note
    [InlineData(3, "ss------")] // the last note goes: the slur ends at the nearest note before it
    [InlineData(1, "sss-----")] // a middle note goes: the slur goes on over the rest
    public void DeletingANoteOfASlur_MovesTheEnd_AndUndoPutsTheSlurBack(int deletedBeat, string expected)
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new SlurCommand([Item(0, 0, 0), Item(0, 0, 3)], false).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var delete = new DeleteSelectionCommand([Item(0, 0, deletedBeat)]);

        var result = delete.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Marks(score));
        Assert.Equal(expected, Marks(TestSongs.RoundTrip(score)));
        AssertEndsAreNotes(score);
        delete.Undo(score);
        Assert.Equal("sss-----", Marks(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DeletingOneNoteOfATwoNoteSlur_TakesTheSlurOff()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new SlurCommand([Item(0, 0, 1), Item(0, 0, 2)], false).Apply(score).Success);

        Assert.True(new DeleteSelectionCommand([Item(0, 0, 2)]).Apply(score).Success);

        Assert.Equal("--------", Marks(score));
    }

    [Fact]
    public void DeletingAnEndNote_AlsoWorksForACut()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new SlurCommand([Item(0, 0, 0), Item(1, 0, 2)], false).Apply(score).Success);

        Assert.True(new CutCommand([Item(1, 0, 2)]).Apply(score).Success);

        Assert.Equal("sssss---", Marks(score));
        AssertEndsAreNotes(score);
    }

    private static void AssertEndsAreNotes(Score score)
    {
        foreach (var beat in score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Where(beat => beat.IsLegatoOrigin))
        {
            var last = beat;
            while (last.IsLegatoOrigin)
            {
                last = last.NextBeat!;
            }

            Assert.NotEmpty(last.Notes);
        }
    }

    private const string FourBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    /// <summary>A screen of four bars with a slur from one note to another, after deleting one bar; Undo must give the song back.</summary>
    private static void DeleteABarUnderASlur(SelectedItem from, SelectedItem to, int deletedBar, string expected)
    {
        using var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(FourBars), "", SongPlace.New, [], []));
        Assert.True(screen.Apply(new SlurCommand([from, to], false)).Success);
        var before = EditTestHelper.SavedContent(screen.Score);
        string marksBefore = Marks(screen.Score);

        var result = screen.Apply(new DeleteBarsCommand(deletedBar, deletedBar));

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Marks(screen.Score));
        Assert.NotEmpty(Stage3Drawing.Symbols(screen.Score));
        Assert.Equal(expected, Marks(TestSongs.RoundTrip(screen.Score)));
        Assert.True(SongParts.PrintedSheet(screen.Score, null, new SheetSettings()).PageCount >= 1);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(marksBefore, Marks(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal(expected, Marks(screen.Score));
    }

    [Fact]
    public void DeletingTheBarASlurLeadsInto_TakesTheSlurOff_AtTheEndAndInTheMiddle()
    {
        DeleteABarUnderASlur(Item(2, 0, 3), Item(3, 0, 0), 3, "------------");
        DeleteABarUnderASlur(Item(1, 0, 3), Item(2, 0, 0), 2, "------------");
    }

    [Fact]
    public void DeletingABarThatASlurGoesOverWholly_KeepsTheSlur()
    {
        DeleteABarUnderASlur(Item(0, 0, 3), Item(2, 0, 0), 1, "---s--------");
    }

    [Fact]
    public void ASlurOnTheLastBeatOfAnOpenedSong_IsTakenOff()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        BeatOf(score, 3, 0, 3).IsLegatoOrigin = true;

        var opened = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        Assert.Equal("----------------", Marks(opened));
    }

    private static string XmlNote(string step, string slur) =>
        $"<note><pitch><step>{step}</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type>{(slur.Length == 0 ? "" : $"<notations><slur type=\"{slur}\" number=\"1\"/></notations>")}</note>";

    /// <summary>A MusicXML song of one bar, C D E F, with a slur from the C to the E.</summary>
    private static Score SlurredXmlSong() => ScoreReader.Load(System.Text.Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><score-partwise version=\"3.1\"><part-list><score-part id=\"P1\"><part-name>Flute</part-name></score-part></part-list>"
        + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>"
        + XmlNote("C", "start") + XmlNote("D", "") + XmlNote("E", "stop") + XmlNote("F", "") + "</measure></part></score-partwise>"));

    private static void AssertSlurFromCToE(Score score)
    {
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var first = beats[0].Notes[0];
        var last = beats[2].Notes[0];
        Assert.True(last.IsSlurDestination);
        Assert.Same(first, last.SlurOrigin);
        Assert.Same(last, first.SlurDestination);
    }

    private static void AssertDraws(Score score)
    {
        for (int track = 0; track < score.Tracks.Count; track++)
        {
            using var page = new EditorPage(score, [track], EditorLayout.Page, 1200);
            Assert.NotEmpty(page.DrawWindow(0).ToList());
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void InASlurFromMusicXml_ChangeAndUndo_GivesTheSlurBack_AndTheBarsDraw(int beat)
    {
        var score = SlurredXmlSong();
        AssertSlurFromCToE(score);
        var command = new SetLengthCommand([Item(0, 0, beat).Position], Duration.Eighth);

        Assert.True(command.Apply(score).Success);
        AssertDraws(score);
        command.Undo(score);

        AssertSlurFromCToE(score);
        AssertDraws(score);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void InASlurFromMusicXml_APastedBeat_Draws_AndUndoKeepsTheSlur(int beat)
    {
        var score = SlurredXmlSong();
        var content = ClipboardContent.Copy(score, [Item(0, 0, beat)], out string problem);
        Assert.Equal("", problem);
        var command = new PasteCommand(content!, new BeatPosition(0, 0, 0, 0, 3));

        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        AssertDraws(score);
        command.Undo(score);

        AssertSlurFromCToE(score);
        AssertDraws(score);
    }

    [Fact]
    public void InASlurFromMusicXml_CopyVoiceDuplicateTrackAndDuplicateSection_DrawAndUndo()
    {
        IEditCommand[] commands = [new CopyVoiceCommand(0, 0, 0, 0, 1, 2, false), new DuplicateTrackCommand(0), new DuplicateSectionCommand(0)];
        foreach (var command in commands)
        {
            var score = SlurredXmlSong();
            score.MasterBars[0].Section = new Section { Marker = "A", Text = "Verse" }; // Duplicate section needs one

            var result = command.Apply(score);
            Assert.True(result.Success, result.Message);
            AssertDraws(score);
            command.Undo(score);

            AssertSlurFromCToE(score);
            AssertDraws(score);
        }
    }

}
