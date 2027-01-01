using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-TRK-TRANSPOSE: Written pitch (a number of semitones the track is read higher or lower than it sounds) and the View line Concert pitch (every staff at the sounding
/// pitch, on screen and in print, off by default): the notes never change, only the staff drawing; a Guitar Pro save keeps the written pitch.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3TransposeTests
{
    private const double PageWidth = 1200;
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 3.2 0.1 3.1 5.1 |";

    /// <summary>Twelve semitone numbers: the usual transposing instruments (B flat +2, A +3, F +7, E flat +9, B flat tenor +14) and their opposites; a guitar already reads +12, so that one is not a change.</summary>
    public static TheoryData<int, bool> TwelveValuesInBothModes()
    {
        var data = new TheoryData<int, bool>();
        foreach (int semitones in new[] { -12, -9, -7, -5, -3, -2, 2, 3, 5, 7, 9, 14, 24 })
        {
            data.Add(semitones, false);
            data.Add(semitones, true);
        }

        return data;
    }

    private static Staff StaffOf(Score score) => score.Tracks[0].Staves[0];

    private static List<Note> NotesOf(Score score) => [.. StaffOf(score).Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)];

    private static string Sound(Score score) => string.Join(",", NotesOf(score).Select(note => (int)note.RealValue));

    private static string Written(Score score) => $"written {SetWrittenPitchCommand.Of(score.Tracks[0])}";

    private static EditorScreen Open(string alphaTex = Notes) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    [Theory]
    [MemberData(nameof(TwelveValuesInBothModes))]
    public void TheSoundingPitch_IsUnchanged_AndAClickOnTheStaffGivesIt_InBothDisplayModes(int semitones, bool concertPitch)
    {
        var score = TestSongs.FromAlphaTex(Notes);
        string soundBefore = Sound(score);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new SetWrittenPitchCommand(0, semitones), Written);

        Assert.Equal($"written {semitones}", applied);
        Assert.Equal(soundBefore, Sound(score));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, concertPitch: concertPitch);
        Assert.True(new SetWrittenPitchCommand(0, semitones).Apply(score).Success);
        var line = page.DrawWindow(0)[0];
        var restBeat = line.Beats.First(spot => spot.Kind == StaffKind.Standard);
        var heads = line.Notes.Where(spot => spot.Kind == StaffKind.Standard).ToList();
        var pitches = heads.Select(head => HitTest.Find(line, restBeat.Box.X + (restBeat.Box.Width / 2), head.Box.Y + (head.Box.Height / 2), 1)?.Pitch).ToList();

        Assert.Equal(4, heads.Count);
        // A staff position names a letter, not a sharp or flat, so a click is exact where the drawn note is plain: at the sounding pitch, or written whole octaves away.
        if (concertPitch || semitones % 12 == 0)
        {
            Assert.Equal(heads.Select(head => (int?)head.Note.RealValue), pitches);
        }

        Assert.Equal(soundBefore, Sound(score));
        Assert.Equal(-semitones, (int)StaffOf(score).DisplayTranspositionPitch);
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(2, 1)]
    [InlineData(2, -2)]
    [InlineData(3, 2)]
    [InlineData(-2, 0)]
    [InlineData(7, -1)]
    [InlineData(9, 1)]
    public void AClickOnTheStaff_GivesTheNoteDrawnThere_WhereTheKeySignatureAsDrawnSpellsIt_WhateverTheWrittenPitch(int semitones, int sharps)
    {
        int[] majorSteps = [0, 2, 4, 5, 7, 9, 11];
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"P\" \\instrument 0 :4 c4 d4 e4 f4 |");
        foreach (var masterBar in score.MasterBars)
        {
            masterBar.KeySignature = (KeySignature)sharps;
        }

        // The page draws the song's key moved by the written pitch, so a head with no sign is the written pitch in that key: pick those.
        Assert.True(new SetWrittenPitchCommand(0, semitones).Apply(score).Success);
        int tonic = ((((int)WrittenKeySignature.Shown(StaffOf(score).Bars[0]) * 7) % 12) + 12) % 12;
        var pitches = Enumerable.Range(55, 20).Where(pitch => majorSteps.Contains((((pitch + semitones) - tonic) % 12 + 12) % 12)).Take(4).ToList();
        var beats = StaffOf(score).Bars[0].Voices[0].Beats;
        for (int index = 0; index < pitches.Count; index++)
        {
            var note = beats[index].Notes[0];
            note.Octave = pitches[index] / 12;
            note.Tone = pitches[index] % 12;
        }

        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var line = page.DrawWindow(0)[0];
        var restBeat = line.Beats.First(spot => spot.Kind == StaffKind.Standard);
        var heads = line.Notes.Where(spot => spot.Kind == StaffKind.Standard).ToList();
        var clicked = heads.Select(head => HitTest.Find(line, restBeat.Box.X + (restBeat.Box.Width / 2), head.Box.Y + (head.Box.Height / 2), 1)?.Pitch).ToList();

        Assert.Equal(pitches.Cast<int?>(), clicked);
    }

    [Fact]
    public void WrittenPitch_MovesTheNoteHeads_AndConcertPitchPutsThemBack()
    {
        var score = TestSongs.FromAlphaTex(Notes);
        Assert.True(new SetWrittenPitchCommand(0, 7).Apply(score).Success);
        double Top(bool concert)
        {
            using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, concertPitch: concert);
            return page.DrawWindow(0)[0].Notes.Where(spot => spot.Kind == StaffKind.Standard).Min(spot => spot.Box.Y);
        }

        var plain = TestSongs.FromAlphaTex(Notes);
        using var plainPage = new EditorPage(plain, [0], EditorLayout.Page, PageWidth);
        double plainTop = plainPage.DrawWindow(0)[0].Notes.Where(spot => spot.Kind == StaffKind.Standard).Min(spot => spot.Box.Y);
        double written = Top(false);
        double concert = Top(true);

        Assert.NotEqual(plainTop, written);
        Assert.Equal(plainTop, concert);
        Assert.Equal(-7, (int)StaffOf(score).DisplayTranspositionPitch);
    }

    [Fact]
    public void ConcertPitch_IsOffByDefault_NeverChangesTheNotesOnFile_AndTheDrawingPutsTheWrittenPitchBack()
    {
        using var screen = Open();
        Assert.True(screen.Apply(new SetWrittenPitchCommand(0, 2)).Success);
        var before = EditTestHelper.SavedContent(screen.Score);
        string sound = Sound(screen.Score);

        Assert.False(screen.ConcertPitch);
        screen.SetConcertPitch(true);
        using var drawn = screen.Draw();

        Assert.True(screen.ConcertPitch);
        Assert.Equal(-2, (int)StaffOf(screen.Score).DisplayTranspositionPitch);
        Assert.Equal(sound, Sound(screen.Score));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void ConcertPitch_IsAViewLine_AndSavedWithTheEditorSettings_OffForAnOldFile()
    {
        var line = EditorMenuBar.Menus.Single(menu => menu.Title == "View").Lines.Single(item => item.Label == "Concert pitch");

        Assert.Equal(MenuSetting.ConcertPitch, line.Setting);
        Assert.False(new EditorSettings().ConcertPitch);
    }

    [Fact]
    public void ThePrintedSheet_FollowsConcertPitch_AndOtherwiseKeepsTheWrittenPitch()
    {
        var concert = TestSongs.FromAlphaTex(Notes);
        var written = TestSongs.FromAlphaTex(Notes);
        Assert.True(new SetWrittenPitchCommand(0, 7).Apply(concert).Success);
        Assert.True(new SetWrittenPitchCommand(0, 7).Apply(written).Success);
        string sound = Sound(concert);

        // The sheet draws a copy of the part and sets it up for print in place, so the copy shows what the print used.
        SheetRenderer.Draw(concert, new SheetSettings().WithConcertPitch(true), 800);
        SheetRenderer.Draw(written, new SheetSettings(), 800);

        Assert.False(new SheetSettings().ConcertPitch);
        // A guitar is written an octave up: concert pitch keeps that octave.
        Assert.Equal(-12, (int)StaffOf(concert).DisplayTranspositionPitch);
        Assert.Equal(-7, (int)StaffOf(written).DisplayTranspositionPitch);
        Assert.Equal(sound, Sound(concert));
    }

    [Fact]
    public void ADrumTrack_AndAnOutOfRangeNumber_AreRefused_AndTheSameNumberAgainToo()
    {
        var drums = TestSongs.FromAlphaTex(GuitarAndDrums);

        Assert.Equal("A drum track has no written pitch.", new SetWrittenPitchCommand(DrumTrack, 2).Apply(drums).Message);
        Assert.Equal("The written pitch goes up or down at most 36 semitones.", new SetWrittenPitchCommand(0, 40).Apply(drums).Message);
        Assert.True(new SetWrittenPitchCommand(0, 2).Apply(drums).Success);
        Assert.Equal("The track is already written 2 semitones higher.", new SetWrittenPitchCommand(0, 2).Apply(drums).Message);
    }

    [Fact]
    public void TheTool_IsInTheToolsMenu_OpensWithTheWrittenPitchNow_AndIsOneUndoStep()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForId("written-pitch")!;
        Assert.Contains(EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines, item => item.Label == "Written pitch…");
        Assert.True(screen.Apply(new SetWrittenPitchCommand(0, 9)).Success);
        var values = ToolValues.Defaults(tool.Fields!);
        Assert.Equal("9", tool.StartWith!(screen).Single().Text);

        var result = tool.Run(screen, values.With("semitones", "-2"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, screen.History.UndoSteps);
        Assert.Equal("Undo Write the track 2 semitones lower", screen.History.UndoText);
        Assert.Equal(-2, SetWrittenPitchCommand.Of(screen.Score.Tracks[0]));
        Assert.True(screen.Undo().Success);
        Assert.Equal(9, SetWrittenPitchCommand.Of(screen.Score.Tracks[0]));
    }

    // Program, strings from the highest, written shift of the staff, shift at concert pitch.
    [Theory]
    [InlineData(25, "E4 B3 G3 D3 A2 E2", -12, -12)]
    [InlineData(72, "E4 B3 G3 D3 A2 E2", 12, 12)]
    [InlineData(43, "E4 B3 G3 D3 A2 E2", -12, -12)]
    [InlineData(56, "E4 B3 G3 D3 A2 E2", -2, 0)]
    [InlineData(66, "E4 B3 G3 D3 A2 E2", -14, 0)]
    [InlineData(0, "E4 B3 G3 D3 A2 E2", -3, 0)]
    [InlineData(25, "E4 B3 G3 D3 A2 E2", -10, -12)]
    [InlineData(25, "E4 B3 G3 D3 A2 E2", -14, -12)]
    [InlineData(25, "D4 B3 G3 D3 G4", -9, -12)]
    [InlineData(25, "A4 E4 C4 G4", 2, 0)]
    [InlineData(25, "E5 A4 D4 G3", -2, 0)]
    public void AtConcertPitch_OnlyAWholeOctaveOfTheInstrumentStays(int program, string tuning, int shift, int expected)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" \\tuning {tuning} :4 0.1 r r r |");
        score.Tracks[0].PlaybackInfo.Program = program;
        StaffOf(score).DisplayTranspositionPitch = shift;

        Assert.Equal(expected, (int)WrittenKeySignature.ConcertShift(StaffOf(score)));
    }
}
