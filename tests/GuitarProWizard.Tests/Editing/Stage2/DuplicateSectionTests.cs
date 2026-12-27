using GuitarProWizard.Core.Music;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Duplicate section and Renumber markers (Bar menu): the section is copied in every track right after itself with the next free letter and " 2" on its name, as one undo step; the letters are put in order.</summary>
[Collection(AlphaTabCollection.Name)]
public class DuplicateSectionTests
{
    // Six bars on a guitar and a drum track: bar n has the fret n (guitar) and a hit of its own (drums); bar 2 has its own tempo; the sections are bars 1-3 (A, Verse) and 4-6 (B, Chorus).
    private const string SixBars =
        "\\title \"T\" \\tempo 120 . \\track \"G\" :4 1.6 1.6 1.6 1.6 | \\tempo 90 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 | 5.6 5.6 5.6 5.6 | 6.6 6.6 6.6 6.6 | " +
        "\\track \"D\" \\instrument percussion :4 36 36 36 36 | 38 38 38 38 | 42 42 42 42 | 36 36 36 36 | 38 38 38 38 | 42 42 42 42 |";

    private static Score Song()
    {
        var score = TestSongs.FromAlphaTex(SixBars);
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "Verse")).Apply(score).Success);
        Assert.True(new SetSectionCommand(3, new SectionMarker("B", "Chorus")).Apply(score).Success);
        return score;
    }

    private static EditorScreen Open() => new(new EditorSong(Song(), "", SongPlace.New, [], []));

    /// <summary>Every bar: its marker, tempo and, for each track, the sounds of its beats.</summary>
    private static string Read(Score score) => string.Join(" / ", score.MasterBars.Select(bar =>
    {
        var marker = SectionMarker.Of(bar);
        string tempo = bar.TempoAutomations.Count > 0 ? bar.TempoAutomations[0].Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-";
        string tracks = string.Join("|", score.Tracks.Select(track => string.Join(",", track.Staves[0].Bars[(int)bar.Index].Voices[0].Beats.Select(beat =>
            beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => EditorCursor.SoundOf(note)))))));
        return $"{bar.Index + 1} {marker.Letter}-{marker.Name} t{tempo} {tracks}";
    }));

    [Fact]
    public void TheSectionOfTheCursorsBar_IsCopiedInEveryTrackAfterItself_KeptByASave_AndUndoneByOneUndo()
    {
        var score = Song();
        var before = Read(score);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new DuplicateSectionCommand(1), Read);

        string[] bars = applied.Split(" / ");
        Assert.Equal(9, bars.Length);
        Assert.Equal(before.Split(" / ")[..3], bars[..3]);
        Assert.Equal("4 C-Verse 2 t120 41,41,41,41|36,36,36,36", bars[3]);
        Assert.Equal("5 - t90 42,42,42,42|38,38,38,38", bars[4]);
        Assert.Equal("6 - t- 43,43,43,43|42,42,42,42", bars[5]);
        Assert.Equal("7 B-Chorus t- 44,44,44,44|36,36,36,36", bars[6]);
    }

    [Fact]
    public void TheCopyHasTheNextFreeLetter_AndTheNameWithATwo_AndTheLastSectionGoesToTheSongsEnd()
    {
        using var screen = Open();
        screen.Cursor.GoToBar(4);

        var result = SectionDuplicateTool.DuplicateRun(screen, new ToolValues());

        Assert.True(result.Success, result.Message);
        Assert.Equal(9, screen.Score.MasterBars.Count);
        Assert.Equal(("C", "Chorus 2"), (SectionMarker.Of(screen.Score.MasterBars[6]).Letter, SectionMarker.Of(screen.Score.MasterBars[6]).Name));
        Assert.Equal("Undo Duplicate section Chorus", screen.History.UndoText);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("7 C-Chorus 2 t- 44,44,44,44|36,36,36,36", Read(screen.Score).Split(" / ")[6]);
        Assert.True(screen.Undo().Success);
        Assert.Equal(6, screen.Score.MasterBars.Count);
    }

    [Fact]
    public void ABarBeforeTheFirstMarker_IsRefusedWithAPlainSentence_AndTheSongStays()
    {
        var score = TestSongs.FromAlphaTex(SixBars);
        Assert.True(new SetSectionCommand(2, new SectionMarker("A", "")).Apply(score).Success);

        var result = new DuplicateSectionCommand(1).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Bar 2 is not in a section. Give the first bar of the section a marker first (Bar menu, Section).", result.Message);
        Assert.Equal(6, score.MasterBars.Count);
    }

    [Fact]
    public void ASectionWithNoName_GetsOnlyTheNextFreeLetter()
    {
        var score = TestSongs.FromAlphaTex(SixBars);
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "")).Apply(score).Success);

        Assert.True(new DuplicateSectionCommand(0).Apply(score).Success);

        Assert.Equal(("B", ""), (SectionMarker.Of(score.MasterBars[6]).Letter, SectionMarker.Of(score.MasterBars[6]).Name));
    }

    [Fact]
    public void ATieInsideTheFirstBarOfTheSection_IsCopied()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 1.6 -.6 3.6 4.6 | 5.6 5.6 5.6 5.6 |");
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "")).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var command = new DuplicateSectionCommand(0);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.True(TestSongs.RoundTrip(score).Tracks[0].Staves[0].Bars[2].Voices[0].Beats[1].Notes[0].IsTieDestination);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private static Note NoteOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    private static Score Marked(string alphaTex, params int[] sectionStarts)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        foreach (int start in sectionStarts)
        {
            Assert.True(new SetSectionCommand(start, new SectionMarker("A", "")).Apply(score).Success);
        }

        return score;
    }

    [Fact]
    public void ANoteHeldIntoTheSection_StaysHeldInTheOriginal_AndOnlyTheFirstPieceOfTheCopyIsStruck()
    {
        const string song = "\\title \"T\" . \\track \"G\" :4 1.6 1.6 1.6 3.6 | -.6.1 | -.6.4 2.6 2.6 2.6 |";
        var score = Marked(song, 1);

        var result = new DuplicateSectionCommand(1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1 held note is struck again at the start of the copy (G).", result.Message);
        Assert.Equal([true, true, false, true], [NoteOf(score, 1, 0).IsTieDestination, NoteOf(score, 2, 0).IsTieDestination, NoteOf(score, 3, 0).IsTieDestination, NoteOf(score, 4, 0).IsTieDestination]);
        EditTestHelper.AssertUndoAndRedo(Marked(song, 1), new DuplicateSectionCommand(1));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void ANoteHeldOutOfTheSection_IsHeldFromTheCopy(int length)
    {
        string filler = string.Concat(Enumerable.Repeat("1.6 1.6 1.6 1.6 | ", length - 1));
        string song = "\\title \"T\" . \\track \"G\" :4 " + filler + "1.6 1.6 1.6 3.6 | -.6 2.6 2.6 2.6 |";
        var score = Marked(song, 0, length);

        var result = new DuplicateSectionCommand(0).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Same(NoteOf(score, 2 * length - 1, 3), NoteOf(score, 2 * length, 0).TieOrigin);
        Assert.Null(NoteOf(score, length - 1, 3).TieDestination);
        EditTestHelper.AssertUndoAndRedo(Marked(song, 0, length), new DuplicateSectionCommand(0));
    }

    [Fact]
    public void TheHeldNoteOfTheCopyKeepsTheExactLength_TheOriginalLosesIt()
    {
        Score Song()
        {
            var score = Marked("\\title \"T\" . \\track \"G\" :4 1.6 1.6 1.6 3.6 | -.6 2.6 2.6 2.6 |", 0, 1);
            NotePerformances.Set(NoteOf(score, 0, 3), new NotePerformance(Velocity: 40, LengthTicks: 2800));
            return score;
        }

        var score = Song();

        Assert.True(new DuplicateSectionCommand(0).Apply(score).Success);

        Assert.Null(NotePerformances.Get(NoteOf(score, 0, 3))!.LengthTicks);
        Assert.Equal(2800, NotePerformances.Get(NoteOf(score, 1, 3))!.LengthTicks);
        EditTestHelper.AssertUndoAndRedo(Song(), new DuplicateSectionCommand(0));
    }

    [Fact]
    public void ATieInTheFirstBarInAnotherTrackAndVoice_IsCopied_AndNothingIsSaid()
    {
        var score = Marked("\\title \"T\" . \\track \"A\" :4 1.6 1.6 1.6 1.6 | \\track \"B\" \\voice :4 r r r r | \\voice 2.5 2.5 r r |", 0);
        score.Tracks[1].Staves[0].Bars[0].Voices[1].Beats[1].Notes[0].IsTieDestination = true;
        GuitarProWizard.Core.Editing.BarRules.Finish(score.Tracks[1].Staves[0].Bars);

        var result = new DuplicateSectionCommand(0).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.True(score.Tracks[1].Staves[0].Bars[1].Voices[1].Beats[1].Notes[0].IsTieDestination);
    }

    [Fact]
    public void RenumberMarkers_PutsTheLettersInOrder_KeepsTheNames_AndIsOneUndoStep()
    {
        var score = TestSongs.FromAlphaTex(SixBars);
        Assert.True(new SetSectionCommand(0, new SectionMarker("C", "Intro")).Apply(score).Success);
        Assert.True(new SetSectionCommand(2, new SectionMarker("A", "Verse")).Apply(score).Success);
        Assert.True(new SetSectionCommand(4, new SectionMarker("", "Outro")).Apply(score).Success);
        Assert.True(new SetSectionCommand(5, new SectionMarker("Z", "End")).Apply(score).Success);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new RenumberMarkersCommand(), Read);

        Assert.Equal(["A-Intro", "B-Verse", "-Outro", "C-End"], applied.Split(" / ").Select(bar => bar.Split(' ')[1]).Where(marker => marker != "-"));
    }

    [Fact]
    public void RenumberMarkers_RefusesWhenTheLettersAreInOrderAlready_OrThereAreNone()
    {
        var score = Song();

        Assert.Equal("The marker letters are in order already.", new RenumberMarkersCommand().Apply(score).Message);
        Assert.Equal("No bar has a marker letter.", new RenumberMarkersCommand().Apply(TestSongs.FromAlphaTex(SixBars)).Message);
    }

    [Fact]
    public void TheBarMenu_HasTheLinesInTheSettledOrder()
    {
        var lines = EditorMenuBar.Menus.Single(menu => menu.Title == "Bar").Lines.Where(line => line.Label.Length > 0).Select(line => line.Label).ToList();
        int repeat = lines.IndexOf("Repeat…");

        Assert.Equal(["Repeat…", "Ending…", "Jump…", "Section…", "Duplicate section", "Renumber markers"], lines.Skip(repeat).Take(6));
    }

    [Fact]
    public void TheCopyOfASection_HasItsPedalMarks()
    {
        var score = Song();
        var bar = score.Tracks[GuitarTrack].Staves[0].Bars[1];
        bar.SustainPedals.Add(new SustainPedalMarker { PedalType = SustainPedalMarkerType.Down, RatioPosition = 0, Bar = bar });
        bar.SustainPedals.Add(new SustainPedalMarker { PedalType = SustainPedalMarkerType.Up, RatioPosition = 0.5, Bar = bar });

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new DuplicateSectionCommand(1), changed =>
            string.Join(" | ", changed.Tracks[GuitarTrack].Staves[0].Bars.Select(copy => string.Join(",", copy.SustainPedals.Select(pedal => pedal.PedalType)))));

        Assert.Equal(" | Down,Up |  |  | Down,Up |  |  |  | ", applied);
    }

    /// <summary>Four bars in two sections of two: the first section starts at the song's tempo, 120, and has 80 from its second bar.</summary>
    private static Score SectionWithATempoChange()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" \\tempo 120 . :4 1.6 1.6 1.6 1.6 | \\tempo 80 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |");
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "")).Apply(score).Success);
        Assert.True(new SetSectionCommand(2, new SectionMarker("B", "")).Apply(score).Success);
        return score;
    }

    private static string StartTempos(Score score) =>
        string.Join(" ", score.MasterBars.Select(bar => BarInfoReader.TempoSetAtStart(bar)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"));

    [Fact]
    public void TheCopyOfASectionWithATempoChange_StartsAtTheTempoTheSectionStartsWith()
    {
        var score = SectionWithATempoChange();

        score.MasterBars[3].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 60, IsVisible = true });

        // The second section starts at 80 without a mark of its own.
        Assert.True(new DuplicateSectionCommand(2).Apply(score).Success);

        Assert.Equal("120 80 - 60 80 60", StartTempos(score));
        Assert.True(score.MasterBars[4].TempoAutomations[0].IsVisible);
        Assert.True(score.MasterBars[5].TempoAutomations[0].IsVisible);
    }

    [Fact]
    public void TheCopyOfASectionWithOneTempo_HasNoMarkThatWouldStopATempoTypedEarlier()
    {
        var score = SectionWithATempoChange();
        score.MasterBars[1].TempoAutomations.Clear();

        Assert.True(new DuplicateSectionCommand(0).Apply(score).Success);

        Assert.Equal("120 - - - - -", StartTempos(score));
    }

    [Fact]
    public void TheCopyStartsAtTheVolumeTheSectionStartsWith()
    {
        var score = SectionWithATempoChange();
        var bars = score.Tracks[0].Staves[0].Bars;
        bars[1].Voices[0].Beats[0].Automations.Add(new Automation { Type = AutomationType.Volume, Value = 12 });
        bars[3].Voices[0].Beats[0].Automations.Add(new Automation { Type = AutomationType.Volume, Value = 4 });

        Assert.True(new DuplicateSectionCommand(2).Apply(score).Success);

        var copy = score.Tracks[0].Staves[0].Bars[4].Voices[0].Beats[0];
        Assert.Equal(12, copy.Automations.Single(automation => automation.Type == AutomationType.Volume).Value);
    }

    [Fact]
    public void TheCopyOfTheFirstSection_StartsWithTheTracksOwnSounds()
    {
        var score = SectionWithATempoChange();
        var track = score.Tracks[0];
        (track.PlaybackInfo.Program, track.PlaybackInfo.Volume, track.PlaybackInfo.Balance) = (27, 14, 6);
        // The text format writes the track's sound on the first beat as well; other songs have it on the track alone.
        track.Staves[0].Bars[0].Voices[0].Beats[0].Automations.Clear();
        var secondBar = track.Staves[0].Bars[1].Voices[0].Beats[0];
        secondBar.Automations.Add(new Automation { Type = AutomationType.Instrument, Value = 30 });
        secondBar.Automations.Add(new Automation { Type = AutomationType.Volume, Value = 4 });

        Assert.True(new DuplicateSectionCommand(0).Apply(score).Success);

        var copy = track.Staves[0].Bars[2].Voices[0].Beats[0];
        // The pan never changes, so the copy needs no mark for it.
        Assert.Equal([(AutomationType.Volume, 14), (AutomationType.Instrument, 27)], copy.Automations.Select(change => (change.Type, change.Value)).Order());
    }

    private static string PickupAndFermata(Score score) => string.Join(" / ", score.MasterBars.Select((bar, index) =>
    {
        var fermatas = bar.Fermata?.Keys().Select(offset => $"{offset}:{bar.Fermata!.Get(offset)!.Type}") ?? [];
        var pedals = score.Tracks[0].Staves[0].Bars[index].SustainPedals.Select(pedal => $"{pedal.PedalType}@{pedal.RatioPosition:0.##}");
        return $"{bar.CalculateDuration()} [{string.Join(",", fermatas)}] [{string.Join(",", pedals)}]";
    }));

    [Theory]
    [InlineData(4)]
    [InlineData(3)]
    public void ASectionWithAPickup_PlaysAsLongAsTheOriginal_WithItsFermataAndPedal(int sixteenths)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 1.6 2.6 3.6 4.6 |");
        Assert.True(new PickupBarCommand(sixteenths).Apply(score).Success);
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "Intro")).Apply(score).Success);
        score.MasterBars[1].AddFermata(0, new Fermata { Type = FermataType.Medium, Length = 1 });
        var bar = score.Tracks[0].Staves[0].Bars[1];
        bar.SustainPedals.Add(new SustainPedalMarker { Bar = bar, PedalType = SustainPedalMarkerType.Down, RatioPosition = 0 });
        bar.SustainPedals.Add(new SustainPedalMarker { Bar = bar, PedalType = SustainPedalMarkerType.Up, RatioPosition = 0.5 });
        BarRules.Finish(score.Tracks[0].Staves[0].Bars.ToList());

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new DuplicateSectionCommand(0), PickupAndFermata);

        string[] bars = applied.Split(" / ");
        Assert.Equal(4, bars.Length);
        Assert.StartsWith($"{sixteenths * 240} ", bars[2]);
        Assert.Equal(bars[1], bars[3]);
        Assert.Contains("Medium", bars[3]);
        Assert.Contains("Down", bars[3]);
    }

    private const string NotCopied = "The repeat that goes past this section was not copied.";

    /// <summary>Six bars, bar n with the fret n, in the sections bars 1-3 (A, Verse) and 4-6 (B, Chorus); each bar starts with its repeat signs.</summary>
    private static Score Repeated(params string[] signs)
    {
        var bars = Enumerable.Range(1, 6).Select(fret => $"{signs[fret - 1]} {fret}.6 {fret}.6 {fret}.6 {fret}.6 |");
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 " + string.Join(" ", bars));
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "Verse")).Apply(score).Success);
        Assert.True(new SetSectionCommand(3, new SectionMarker("B", "Chorus")).Apply(score).Success);
        return score;
    }

    /// <summary>The frets in the order the bars are played.</summary>
    private static string Played(Score score) => string.Join(" ", GuitarProWizard.Core.Export.PlayedBarOrder.Read(score)
        .Select(bar => (int)score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Notes[0].Fret));

    private static void AssertPlays(Score score, int cursorBar, string played, string message)
    {
        var before = EditTestHelper.SavedContent(score);
        var command = new DuplicateSectionCommand(cursorBar);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(played, Played(score));
        Assert.Equal(message, result.Message ?? "");
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TheEndOfARepeatThatStartsBeforeTheSection_IsNotCopied()
    {
        var score = Repeated("", "\\ro", "", "", "\\rc 2", "");

        AssertPlays(score, 3, "1 2 3 4 5 2 3 4 5 6 4 5 6", NotCopied);
    }

    [Fact]
    public void TheStartOfARepeatThatEndsAfterTheSection_IsNotCopied()
    {
        var score = Repeated("", "\\ro", "", "", "\\rc 2", "");

        AssertPlays(score, 0, "1 2 3 1 2 3 4 5 2 3 1 2 3 4 5 6", NotCopied);
    }

    [Fact]
    public void TheSecondEndingOfARepeatThatStartsBeforeTheSection_IsNotCopied()
    {
        var score = Repeated("", "\\ro", "\\ae 1 \\rc 2", "\\ae 2", "", "");

        AssertPlays(score, 3, "1 2 3 2 4 5 6 4 5 6", NotCopied);
    }

    [Fact]
    public void ARepeatWhollyInsideTheSection_WithItsEndings_IsCopied()
    {
        var score = Repeated("", "", "", "\\ro", "\\ae 1 \\rc 2", "\\ae 2");

        AssertPlays(score, 3, "1 2 3 4 5 4 6 4 5 4 6", "");
    }

    [Theory]
    [InlineData("Bridge", "Verse 2", "Verse 3")]
    [InlineData("verse 2", "Verse 3", "Verse 4")]
    public void TheCopyTakesTheFirstFreeNumber(string otherName, string firstName, string secondName)
    {
        var score = Song();
        Assert.True(new SetSectionCommand(3, new SectionMarker("B", otherName)).Apply(score).Success);

        Assert.True(new DuplicateSectionCommand(0).Apply(score).Success);
        Assert.True(new DuplicateSectionCommand(0).Apply(score).Success);

        // The second copy goes right behind the section, in front of the first one.
        Assert.Equal((secondName, firstName), (SectionMarker.Of(score.MasterBars[3]).Name, SectionMarker.Of(score.MasterBars[6]).Name));
    }
}
