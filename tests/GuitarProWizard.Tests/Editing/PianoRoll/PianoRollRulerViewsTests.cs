using System.Text.Json;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// SS-PR-S2-16: the chord names above the roll (FR-S14), the tempo line (FR-S15), a time signature, a key signature and bars put in or taken out from the ruler
/// (FR-S17 to FR-S19), the help list with its search (FR-P11), opening a song in the roll (FR-T15) and each song's last view (FR-T16).
/// </summary>
public class PianoRollRulerViewsTests
{
    private const int Quarter = 960;
    private const int Bar = Quarter * 4;
    private const int PixelsDifferentEnough = 30;
    private const string FourBars = "\\title \"T\" \\tempo 120 . :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";
    private const string NoTempoBars = "\\title \"T\" . :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";
    private const string TwoTempos = "\\title \"T\" \\tempo 120 . :4 0.6 2.6 3.6 5.6 | \\tempo 90 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";
    private const string Chords = "\\title \"T\" . :4 0.6 {ch \"Am\"} 2.6 3.6 5.6 | 0.6 2.6 3.6 {ch \"G7\"} 5.6 | 0.6 2.6 3.6 5.6 |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId, params (string Key, string Text)[] settings)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        var values = settings.Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return tool.Run(screen, values);
    }

    private static bool SameContent(Dictionary<string, string> first, Dictionary<string, string> second) =>
        first.Count == second.Count && first.All(pair => second.TryGetValue(pair.Key, out string? other) && other == pair.Value);

    private static SKBitmap Render(string alphaTex, Func<RollRulerMarks, RollRulerMarks> changeMarks)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        var model = RollModel.Build(score, 0, 0);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.SetSong(model.Time);
        var input = new RollPaintInput(model, view, RollColours.Light, new HashSet<SelectedItem>(), 0, changeMarks(RollRulerMarks.From(score)));
        return RollPainter.Render(input);
    }

    /// <summary>How many pixels of the rows between the two heights differ clearly between the two pictures.</summary>
    private static int DifferingPixels(SKBitmap first, SKBitmap second, double fromY, double toY)
    {
        int count = 0;
        for (int y = (int)fromY; y < (int)toY; y++)
        {
            for (int x = (int)RollViewport.KeyColumnWidth; x < first.Width; x++)
            {
                var one = first.GetPixel(x, y);
                var other = second.GetPixel(x, y);
                int distance = Math.Abs(one.Red - other.Red) + Math.Abs(one.Green - other.Green) + Math.Abs(one.Blue - other.Blue);
                count += distance > PixelsDifferentEnough ? 1 : 0;
            }
        }

        return count;
    }

    // ----- Chord names above the roll (FR-S14) -----

    [Fact]
    public void ChordNames_AreReadWithTheTickOfTheirBeat()
    {
        var marks = RollRulerMarks.From(TestSongs.FromAlphaTex(Chords));

        Assert.Equal([(0L, "Am"), (Bar + (2L * Quarter), "G7")], marks.Chords);
    }

    [Fact]
    public void ChordNames_OfASongWithNone_AreEmpty()
    {
        Assert.Empty(RollRulerMarks.From(TestSongs.FromAlphaTex(FourBars)).Chords);
    }

    [Fact]
    public void Paint_ChordNamesFillTheStripUnderTheBarNumbers_AndNothingAbove()
    {
        using var withChords = Render(Chords, marks => marks);
        using var without = Render(Chords, marks => marks with { Chords = [] });

        Assert.True(DifferingPixels(withChords, without, RollViewport.ChordRowTop, RollViewport.RulerHeight) > 0);
        Assert.Equal(0, DifferingPixels(withChords, without, 0, RollViewport.ChordRowTop));
        Assert.Equal(0, DifferingPixels(withChords, without, RollViewport.RulerHeight, without.Height));
    }

    [Fact]
    public void Paint_ChordNamesLookTheSame_WhenTheSongHasARepeatSign()
    {
        using var plain = Render(Chords, marks => marks);
        using var repeated = Render(Chords, marks => marks with { Repeats = [(2, false)] });

        Assert.True(DifferingPixels(plain, repeated, RollViewport.SectionRowHeight, RollViewport.ChordRowTop) > 0);
        Assert.Equal(0, DifferingPixels(plain, repeated, RollViewport.ChordRowTop, RollViewport.RulerHeight));
    }

    // ----- Tempo line (FR-S15) -----

    [Fact]
    public void TempoLine_HasEachDifferentTempoAtItsTick_AndLeavesOutARepeat()
    {
        var marks = RollRulerMarks.From(TestSongs.FromAlphaTex(TwoTempos));

        Assert.Equal([(0L, 120.0), (Bar, 90.0)], marks.TempoLine);
    }

    [Fact]
    public void Paint_TheTempoLineSitsInTheBarNumbersRow_AndASingleTempoDrawsNone()
    {
        using var withLine = Render(TwoTempos, marks => marks);
        using var withoutLine = Render(TwoTempos, marks => marks with { TempoLine = [] });
        using var single = Render(FourBars, marks => marks);
        using var singleWithout = Render(FourBars, marks => marks with { TempoLine = [] });

        Assert.True(DifferingPixels(withLine, withoutLine, RollViewport.SectionRowHeight, RollViewport.ChordRowTop) > 0);
        Assert.Equal(0, DifferingPixels(withLine, withoutLine, RollViewport.ChordRowTop, withLine.Height));
        Assert.Equal(0, DifferingPixels(single, singleWithout, 0, single.Height));
    }

    [Fact]
    public void Ruler_IsTheSectionStrip_TheBarRow_AndTheChordStrip()
    {
        Assert.Equal(RollViewport.SectionRowHeight + RollViewport.BarRowHeight + RollViewport.ChordRowHeight, RollViewport.RulerHeight);
        Assert.Equal(RollViewport.SectionRowHeight + RollViewport.BarRowHeight, RollViewport.ChordRowTop);
    }

    // ----- Time signature, key signature, insert and delete bars (FR-S17 to FR-S19) -----

    [Fact]
    public void TimeSignatureFromABar_SetsItFromThatBar_AsOneUndoStep()
    {
        var screen = Open(FourBars);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, "time-signature-from-bar", (RollBarTools.BarKey, "3"), (RollBarTools.BeatsKey, "3"), (RollBarTools.UnitKey, "4"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(4, screen.Score.MasterBars[1].TimeSignatureNumerator);
        Assert.Equal(3, screen.Score.MasterBars[2].TimeSignatureNumerator);
        Assert.True(screen.Undo().Success);
        Assert.True(SameContent(before, EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void TimeSignatureFromABar_BeyondTheSong_IsRefusedAndNothingChanges()
    {
        var screen = Open(FourBars);

        var result = Run(screen, "time-signature-from-bar", (RollBarTools.BarKey, "40"));

        Assert.False(result.Success);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void KeySignatureFromABar_SetsItFromThatBar_AsOneUndoStep()
    {
        var screen = Open(FourBars);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, "key-signature-from-bar", (RollBarTools.BarKey, "2"), (RollBarTools.KeyKey, "G Major"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(KeySignature.C, screen.Score.MasterBars[0].KeySignature);
        Assert.Equal(KeySignature.G, screen.Score.MasterBars[1].KeySignature);
        Assert.True(screen.Undo().Success);
        Assert.True(SameContent(before, EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void KeySignatureFromABar_WithAnUnknownKey_AsksForOneFromTheList()
    {
        var screen = Open(FourBars);

        var result = Run(screen, "key-signature-from-bar", (RollBarTools.KeyKey, "Hmm"));

        Assert.False(result.Success);
        Assert.Contains("Choose a key", result.Message, StringComparison.Ordinal);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void InsertBars_PutsEmptyBarsBeforeTheBar_ForEveryTrack_AsOneUndoStep()
    {
        var screen = Open(FourBars);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, "insert-bars-from-ruler", (RollBarTools.BarKey, "3"), (RollBarTools.CountKey, "2"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(6, screen.Score.MasterBars.Count);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Empty(RollModel.Build(screen.Score, 0, 0).NotesInBar(2));
        Assert.Equal(4, RollModel.Build(screen.Score, 0, 0).NotesInBar(4).Count);
        Assert.True(screen.Undo().Success);
        Assert.True(SameContent(before, EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void DeleteBars_TakesTheBarsOut_AsOneUndoStep()
    {
        var screen = Open(FourBars);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, "delete-bars-from-ruler", (RollBarTools.BarKey, "2"), (RollBarTools.CountKey, "2"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.True(SameContent(before, EditTestHelper.SavedContent(screen.Score)));
    }

    [Theory]
    [InlineData(NoTempoBars)]
    [InlineData("\\title \"T\" . :4 r r r r | r r r r |")]
    public void DeleteBars_OfTheFirstBar_UndoesExactly(string alphaTex)
    {
        var screen = Open(alphaTex);
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(Run(screen, "delete-bars-from-ruler").Success);
        Assert.True(screen.Undo().Success);

        var after = EditTestHelper.SavedContent(screen.Score);
        foreach (var pair in before.Where(pair => !after.TryGetValue(pair.Key, out string? other) || other != pair.Value))
        {
            string other = after.GetValueOrDefault(pair.Key, "");
            int at = Enumerable.Range(0, Math.Min(pair.Value.Length, other.Length)).FirstOrDefault(index => pair.Value[index] != other[index], Math.Min(pair.Value.Length, other.Length));
            Assert.Fail($"{pair.Key} differs at {at}:\nBEFORE {pair.Value[Math.Max(0, at - 200)..Math.Min(pair.Value.Length, at + 300)]}\nAFTER {other[Math.Max(0, at - 200)..Math.Min(other.Length, at + 300)]}");
        }
    }

    [Fact]
    public void DeleteBars_BeyondTheSong_IsRefusedAndNothingChanges()
    {
        var screen = Open(FourBars);

        var result = Run(screen, "delete-bars-from-ruler", (RollBarTools.BarKey, "9"));

        Assert.False(result.Success);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    public static TheoryData<string> BarCommandNames => new() { "time", "key", "insert", "delete", "deletefirst", "insertfirst" };

    [Theory]
    [MemberData(nameof(BarCommandNames))]
    public void BarCommands_UndoExactly_RedoTheSame_AndSaveAsMidi(string name)
    {
        IEditCommand NewCommand() => name switch
        {
            "time" => new TimeSignatureCommand(2, 3, 4),
            "key" => new KeySignatureCommand(1, GuitarProWizard.Core.Pitch.KeyPick.Parse("D Major")!.Value.Key),
            "insert" => new InsertBarsCommand(2, 1),
            "insertfirst" => new InsertBarsCommand(0, 1),
            "deletefirst" => new DeleteBarsCommand(0, 0),
            _ => new DeleteBarsCommand(1, 1),
        };

        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(FourBars), NewCommand());
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(FourBars), NewCommand());
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(FourBars), NewCommand());
    }

    [Fact]
    public void BarTools_AreOnTheRollMenuAndFindATool_WithNoKey()
    {
        foreach (string id in new[] { "time-signature-from-bar", "key-signature-from-bar", "insert-bars-from-ruler", "delete-bars-from-ruler" })
        {
            var tool = EditorTools.Registry.ForId(id)!;

            Assert.Equal(BarTools.Group, tool.Group);
            Assert.Equal(EditorKeyScope.Roll, tool.Key.Scope);
            Assert.StartsWith(EditorKeys.NoKey, tool.Key.Keys, StringComparison.Ordinal);
            Assert.Equal(ToolNeeds.Song, tool.Needs);
        }
    }

    [Fact]
    public void KeyChoices_NameEveryKeyOfTheKeyPickers()
    {
        Assert.Contains("C Major", RollBarTools.KeyChoices);
        Assert.Contains("A Minor", RollBarTools.KeyChoices);
        Assert.All(RollBarTools.KeyChoices, choice => Assert.NotNull(GuitarProWizard.Core.Pitch.KeyPick.Parse(choice)));
    }

    // ----- The roll's help is the Shortcuts window (FR-P11) -----

    [Fact]
    public void Help_TheMouseGesturesAreLinesOfTheShortcutsList_AfterTheRollsKeys()
    {
        var rows = AppKeys.Rows();

        Assert.Contains(rows, row => row.Group == RollHelp.MouseGroup && row.Caption == "Right-drag");
        Assert.Contains(rows, row => row.Group == EditorKeys.RollGroup && row.Caption == "V" && row.Words.Contains("Pencil", StringComparison.Ordinal));
        Assert.DoesNotContain(rows, row => row.Caption.StartsWith("NoKey", StringComparison.Ordinal));
        Assert.True(rows.ToList().FindIndex(row => row.Group == RollHelp.MouseGroup) > rows.ToList().FindLastIndex(row => row.Group == EditorKeys.RollGroup));
    }

    [Fact]
    public void Help_TheRollsCtrlKeysAreLines_SoCopyFindsCtrlC()
    {
        var rows = AppKeys.Rows();

        Assert.Contains(AppKeys.Filter(rows, "copy"), row => row.Group == EditorKeys.RollGroup && row.Caption == "Ctrl+C");
        Assert.All(RollHelp.CtrlKeyRows.Select(line => line.Caption), key => Assert.Contains(rows, row => row.Group == EditorKeys.RollGroup && row.Caption == key));
        Assert.Contains(AppKeys.Filter(rows, "drop"), row => row.Group == RollHelp.MouseGroup && row.Caption == "Drop a .mid file");
        Assert.Contains(AppKeys.Filter(rows, "stamp"), row => row.Group == RollHelp.MouseGroup && row.Caption == "Mouse wheel with the Stamp");
        Assert.Contains(AppKeys.Filter(rows, "repeat"), row => row.Group == RollHelp.MouseGroup && row.Caption == "Drag the repeat button");
        Assert.Contains(AppKeys.Filter(rows, "handle"), row => row.Group == RollHelp.MouseGroup);
        Assert.Contains(AppKeys.Filter(rows, "double-click the ruler"), row => row.Group == RollHelp.MouseGroup);
    }

    [Fact]
    public void Help_SearchKeepsTheRowsThatHoldEveryTypedWord_WhateverTheCapitals()
    {
        var rows = AppKeys.Rows();

        Assert.Equal(rows.Count, AppKeys.Filter(rows, "  ").Count);
        Assert.Contains(AppKeys.Filter(rows, "PENCIL"), row => row.Caption == "V");
        var gestures = AppKeys.Filter(rows, "double click").Where(row => row.Group == RollHelp.MouseGroup).ToList();
        Assert.Equal(4, gestures.Count);
        Assert.All(gestures, row => Assert.Contains("Double-click", row.Caption, StringComparison.Ordinal));
        Assert.Empty(AppKeys.Filter(rows, "zzzz"));
        Assert.Empty(AppKeys.Filter(rows, "pencil zzzz"));
    }

    [Fact]
    public void Help_SearchFindsAGestureByItsKeyWords_AndTheRollByItsGroupName()
    {
        var rows = AppKeys.Rows();

        Assert.Contains(AppKeys.Filter(rows, "ctrl wheel"), row => row.Caption == "Ctrl + mouse wheel");
        Assert.DoesNotContain(AppKeys.Filter(rows, "drag"), row => row.Group == "Everywhere");
        var pianoRoll = AppKeys.Filter(rows, EditorKeys.RollGroup);
        Assert.All(rows.Where(row => row.Group is EditorKeys.RollGroup or RollHelp.MouseGroup), row => Assert.Contains(row, pianoRoll));
        Assert.Contains(AppKeys.Filter(rows, "."), row => row.Caption == "Ctrl+.");
    }

    [Fact]
    public void HelpTool_AsksTheRollToOpenItsHelp_WithNoSongChangeAndNoUndoStep()
    {
        var screen = Open(FourBars);
        var roll = new CountingRoll();
        screen.RollView = roll;
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(Run(screen, "roll-help").Success);

        Assert.Equal(1, roll.HelpOpened);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.True(SameContent(before, EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void HelpTool_WithoutARoll_SaysSo()
    {
        Assert.Equal("Show the piano roll first (F3).", Run(Open(FourBars), "roll-help").Message);
    }

    [Fact]
    public void HelpTool_IsOnTheRollMenuAndFindATool_WithNoKey()
    {
        var tool = EditorTools.Registry.ForId("roll-help")!;

        Assert.Equal(RollViewTools.ViewGroup, tool.Group);
        Assert.Equal(EditorKeyScope.Roll, tool.Key.Scope);
        Assert.StartsWith(EditorKeys.NoKey, tool.Key.Keys, StringComparison.Ordinal);
    }

    // ----- Open a song in the roll (FR-T15) -----

    [Fact]
    public void OpenSongInRollTool_AsksTheRollToOpenASong_WithNoSongChangeAndNoUndoStep()
    {
        var screen = Open(FourBars);
        var roll = new CountingRoll();
        screen.RollView = roll;

        Assert.True(Run(screen, "open-song-in-roll").Success);

        Assert.Equal(1, roll.SongsOpened);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void OpenSongInRollTool_IsOnTheRollMenuAndFindATool_WithNoKey()
    {
        var tool = EditorTools.Registry.ForId("open-song-in-roll")!;

        Assert.Equal(RollViewTools.ViewGroup, tool.Group);
        Assert.StartsWith(EditorKeys.NoKey, tool.Key.Keys, StringComparison.Ordinal);
    }

    // ----- The last view of each song (FR-T16) -----

    private static string SongPath(string name) => Path.Combine(Path.GetTempPath(), "claude", "s2-a16-songs", name);

    [Fact]
    public void SongViews_ARememberedSongReopensInItsView_AnUnknownSongHasNone()
    {
        var settings = new EditorSettings();

        RollSongViews.Remember(settings, SongPath("a.gp"), MusicViewKind.Roll);
        RollSongViews.Remember(settings, SongPath("b.gp"), MusicViewKind.Split);

        Assert.Equal(MusicViewKind.Roll, RollSongViews.ViewOf(settings, SongPath("a.gp")));
        Assert.Equal(MusicViewKind.Split, RollSongViews.ViewOf(settings, SongPath("b.gp")));
        Assert.Null(RollSongViews.ViewOf(settings, SongPath("c.gp")));
    }

    [Fact]
    public void SongViews_ANewChoiceReplacesTheOldOne_AndTheNameIgnoresCapitals()
    {
        var settings = new EditorSettings();

        RollSongViews.Remember(settings, SongPath("a.gp"), MusicViewKind.Roll);
        RollSongViews.Remember(settings, SongPath("A.GP"), MusicViewKind.Score);

        Assert.Single(settings.SongViews);
        Assert.Equal(MusicViewKind.Score, RollSongViews.ViewOf(settings, SongPath("a.gp")));
    }

    [Fact]
    public void SongViews_ASongWithoutAFileIsNotRemembered()
    {
        var settings = new EditorSettings();

        RollSongViews.Remember(settings, "", MusicViewKind.Roll);

        Assert.Empty(settings.SongViews);
        Assert.Null(RollSongViews.ViewOf(settings, ""));
    }

    [Fact]
    public void SongViews_TheOldestSongsDropOffAfterTheMost()
    {
        var settings = new EditorSettings();

        for (int number = 0; number < RollSongViews.MostSongs + 5; number++)
        {
            RollSongViews.Remember(settings, SongPath($"song{number}.gp"), MusicViewKind.Roll);
        }

        Assert.Equal(RollSongViews.MostSongs, settings.SongViews.Count);
        Assert.Null(RollSongViews.ViewOf(settings, SongPath("song0.gp")));
        Assert.Equal(MusicViewKind.Roll, RollSongViews.ViewOf(settings, SongPath($"song{RollSongViews.MostSongs + 4}.gp")));
    }

    [Fact]
    public void SongViews_AreKeptInTheSettingsFile()
    {
        var settings = new EditorSettings();
        RollSongViews.Remember(settings, SongPath("a.gp"), MusicViewKind.Split);

        var reread = JsonSerializer.Deserialize<EditorSettings>(JsonSerializer.Serialize(settings))!;

        Assert.Equal(MusicViewKind.Split, RollSongViews.ViewOf(reread, SongPath("a.gp")));
    }

    /// <summary>A roll that only counts the help and the song it was asked to open.</summary>
    private sealed class CountingRoll : IRollViewHost
    {
        public int HelpOpened { get; private set; }

        public int SongsOpened { get; private set; }

        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);

        public EditResult ShowHelp()
        {
            HelpOpened++;
            return EditResult.Done([]);
        }

        public EditResult OpenSongInRoll()
        {
            SongsOpened++;
            return EditResult.Done([]);
        }
    }

    [Fact]
    public void SongViews_ASongRememberedAgain_IsTheNewestOne()
    {
        var settings = new EditorSettings();
        RollSongViews.Remember(settings, SongPath("daily.gp"), MusicViewKind.Roll);
        RollSongViews.Remember(settings, SongPath("other.gp"), MusicViewKind.Score);

        RollSongViews.Remember(settings, SongPath("daily.gp"), MusicViewKind.Split);
        for (int song = 1; song < RollSongViews.MostSongs; song++)
        {
            RollSongViews.Remember(settings, SongPath($"{song}.gp"), MusicViewKind.Score);
        }

        Assert.Equal(MusicViewKind.Split, RollSongViews.ViewOf(settings, SongPath("daily.gp")));
        Assert.Null(RollSongViews.ViewOf(settings, SongPath("other.gp")));
    }

}
