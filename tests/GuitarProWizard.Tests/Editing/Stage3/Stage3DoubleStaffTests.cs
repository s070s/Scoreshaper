using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Loading;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>Double staff for keyboard tracks: two staves split at one pitch, every note sounding the same after a save and reopen, one undo step, a brace in the print.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3DoubleStaffTests
{
    private const string Header = "\\title \"P\" . ";
    private const string PianoTrack = "\\track \"Piano\" \\instrument 0 :4 (c5 c3) e4 g2 b4 | :4 c4 b3 d5 c2 |";
    private const string PianoSong = Header + PianoTrack;
    private const string PianoAndGuitar = PianoSong + " \\track \"Guitar\" \\instrument 25 :4 5.6 6.6 7.6 8.6 | :4 5.6 6.6 7.6 8.6 |";
    private const string PianoAndDrums = PianoSong + " \\track \"Drums\" \\instrument percussion :4 42 38 42 38 | :4 42 38 42 38 |";

    private const string OneStaff = "G2 C3+C5 E4 G2 B4 | G2 C4 B3 D5 C2";
    private const string TwoStavesAtMiddleC = "G2 C5 E4 r B4 | G2 C4 r D5 r || F4 C3 r G2 r | F4 r B3 r C2";

    private static Score Song(string alphaTex = PianoSong) => TestSongs.FromAlphaTex(alphaTex);

    /// <summary>Each staff of the first track: bar by bar its clef and what each beat holds (the pitches low to high, or r for a rest).</summary>
    private static string Read(Score score) => string.Join(" || ", score.Tracks[0].Staves.Select(staff =>
        string.Join(" | ", staff.Bars.Select(bar => bar.Clef + " " + string.Join(" ", bar.Voices[0].Beats.Select(beat =>
            beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.OrderBy(note => note.RealValue).Select(note => NoteNames.ToName((int)note.RealValue)))))))));

    /// <summary>What sounds in the first track, whichever staff holds it: bar, start in ticks, sounding pitch, length, sorted.</summary>
    private static List<string> Sounding(Score score) =>
        [.. score.Tracks[0].Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat =>
            beat.Notes.Select(note => $"{beat.Voice.Bar.Index}@{Math.Round(beat.DisplayStart)}:{(int)note.RealValue}:{Math.Round(beat.DisplayDuration)}")).Order()];

    [Fact]
    public void TwoStaves_SplitAtMiddleC_NotesFromCUpStayAbove_TheRestGoBelow_EveryNoteSoundsTheSame_KeptByASave_AndUndoneByUndo()
    {
        var score = Song();
        var sounding = Sounding(score);
        Assert.Equal(OneStaff, Read(score));

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new SetStavesCommand(0, true), Read);

        Assert.Equal(TwoStavesAtMiddleC, applied);
        Assert.Equal(OneStaff, Read(score));
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        Assert.Equal(2, score.Tracks[0].Staves.Count);
        Assert.Equal(sounding, Sounding(score));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(TwoStavesAtMiddleC, Read(reopened));
        Assert.Equal(sounding, Sounding(reopened));
    }

    [Fact]
    public void ASplitPitch_DecidesWhereEachNoteGoes_AndTheSecondStaffHasTheSameBeats()
    {
        var score = Song();
        var sounding = Sounding(score);

        Assert.True(new SetStavesCommand(0, true, 72).Apply(score).Success);

        Assert.Equal("G2 C5 r r r | G2 r r D5 r || F4 C3 E4 G2 B4 | F4 C4 B3 r C2", Read(score));
        Assert.Equal(sounding, Sounding(score));
        var upper = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => Math.Round(beat.DisplayStart)).ToList();
        var lower = score.Tracks[0].Staves[1].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => Math.Round(beat.DisplayStart)).ToList();
        Assert.Equal(upper, lower);
    }

    [Fact]
    public void OneStaff_PutsTheNotesBackTogether_UndoGivesTheTwoStavesBack_AndTwoStavesAgainSplitsAtTheNewPitch()
    {
        var score = Song();
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        var history = new EditHistory(score);
        var sounding = Sounding(score);

        Assert.True(history.Do(new SetStavesCommand(0, false)).Success);
        Assert.Equal(OneStaff, Read(score));
        Assert.Equal(sounding, Sounding(score));
        history.Undo();
        Assert.Equal(TwoStavesAtMiddleC, Read(score));

        Assert.True(history.Do(new SetStavesCommand(0, true, 72)).Success);
        Assert.Equal("G2 C5 r r r | G2 r r D5 r || F4 C3 E4 G2 B4 | F4 C4 B3 r C2", Read(score));
        Assert.Equal(sounding, Sounding(score));
        history.Undo();
        Assert.Equal(TwoStavesAtMiddleC, Read(score));
        history.Redo();
        Assert.Equal("G2 C5 r r r | G2 r r D5 r || F4 C3 E4 G2 B4 | F4 C4 B3 r C2", Read(score));
    }

    [Fact]
    public void Refused_ForAGuitarAndADrumTrack_ForOneStaffOnOneStaff_ForAPitchOutsideMidi_AndWhenTheStavesNoLongerAlign()
    {
        var score = Song(PianoAndGuitar);
        var guitar = new SetStavesCommand(1, true).Apply(score);
        Assert.False(guitar.Success);
        Assert.Contains("keyboard track", guitar.Message);
        Assert.Single(score.Tracks[1].Staves);

        Assert.False(new SetStavesCommand(1, true).Apply(Song(PianoAndDrums)).Success);
        Assert.Contains("one staff already", new SetStavesCommand(0, false).Apply(Song()).Message);
        Assert.Contains("split pitch", new SetStavesCommand(0, true, 200).Apply(Song()).Message);

        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        var lower = score.Tracks[0].Staves[1].Bars[0].Voices[0];
        Assert.True(new SplitCommand([new BeatPosition(0, 1, 0, 0, 0)]).Apply(score).Success);
        Assert.NotEqual(lower.Beats.Count, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);
        string apart = new SetStavesCommand(0, false).Apply(score).Message;
        Assert.Contains("other beats in the two staves", apart);
        Assert.Equal(2, score.Tracks[0].Staves.Count);
    }

    [Fact]
    public void TheTool_IsInTheTracksGroup_ChoosesTwoStavesAtAPitch_AsOneUndoStepNamedMakeTwoStaves()
    {
        var tool = EditorTools.Registry.ForAction(EditorAction.DoubleStaff)!;
        Assert.Equal("Double staff…", tool.MenuLabel);
        Assert.Equal(TrackTools.Group, tool.Group);

        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        var values = new ToolValues(new Dictionary<string, string> { [StaffTools.StavesKey] = StaffTools.TwoChoice, [StaffTools.PitchKey] = "C4" });
        Assert.True(StaffTools.Run(screen, values).Success);
        Assert.Equal(TwoStavesAtMiddleC, Read(screen.Score));
        Assert.Equal("Undo Make two staves", screen.History.UndoText);
        Assert.True(screen.Undo().Success);
        Assert.Equal(OneStaff, Read(screen.Score));
    }

    [Fact]
    public void ThePrint_JoinsTheTwoStavesWithABrace_AndShowsTheBassClefOnTheLowerStaff()
    {
        var one = Song();
        var two = Song();
        Assert.True(new SetStavesCommand(0, true).Apply(two).Success);

        Assert.Contains(MusicFontSymbol.Brace, Stage3Drawing.Symbols(two));
        Assert.DoesNotContain(MusicFontSymbol.Brace, Stage3Drawing.Symbols(one));
        Assert.Contains(MusicFontSymbol.FClef, Stage3Drawing.Symbols(two));
        Assert.DoesNotContain(MusicFontSymbol.FClef, Stage3Drawing.Symbols(one));
    }

    private const string PianoWithChordName = Header + "\\track \"Piano\" \\instrument 0 :4 (c5 c3){ch \"C\"} e4 g2 b4 | :4 c4 b3 d5 c2 |";

    /// <summary>Each staff of the first track: the chord name, text and lyrics of every beat that has one.</summary>
    private static string Words(Score score) => string.Join(" || ", score.Tracks[0].Staves.Select(staff =>
        string.Join(" | ", staff.Bars.SelectMany(bar => bar.Voices[0].Beats)
            .Select(beat => $"{beat.ChordId},{beat.Text},{string.Join("-", beat.Lyrics ?? new List<string>())}")
            .Where(words => words != ",,"))));

    private static void AssertDraws(Score score)
    {
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200);
        Assert.NotEmpty(page.DrawWindow(0));
    }

    [Fact]
    public void TwoStaves_LeaveChordNameLyricsAndTextOnTheUpperStaff_AndTheEditorDrawsTheSong()
    {
        var score = Song(PianoWithChordName);
        var first = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        first.Text = "soft";
        first.Lyrics = new List<string> { "la" };
        Assert.False(string.IsNullOrEmpty(first.ChordId));

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new SetStavesCommand(0, true), Words);

        Assert.Equal($"{first.ChordId},soft,la || ", applied);
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        AssertDraws(score);
        AssertDraws(TestSongs.RoundTrip(score));
    }

    [Fact]
    public void AChordNameThatPointsToNoChord_IsTakenOffWhenTheSongIsRead()
    {
        var score = Song();
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].ChordId = "gone";

        var reopened = TestSongs.RoundTrip(score);

        Assert.Null(reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].ChordId);
        AssertDraws(reopened);
    }

    /// <summary>A 3/4 piano track on two staves: a whole-bar rest (or empty space) above a dotted half in the lower staff.</summary>
    private static Score WholeBarAboveDottedHalf(bool isEmptySpace)
    {
        var score = Song(Header + "\\track \"Piano\" \\instrument 0 \\ts 3 4 :2 c3{d} |");
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        var upper = score.Tracks[0].Staves[0].Bars[0];
        upper.Voices[0].Beats[0].Duration = Duration.Whole;
        upper.Voices[0].Beats[0].Dots = 0;
        upper.Voices[0].Beats[0].IsEmpty = isEmptySpace;
        AddVoiceCommand.Finish([upper]);
        return score;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneStaff_IntoAWholeBarRestOrEmptySpace_TheNoteIsDrawnPlayedAndSaved_AndUndone(bool isEmptySpace)
    {
        var score = WholeBarAboveDottedHalf(isEmptySpace);
        var sounding = Sounding(score);

        var result = new SetStavesCommand(0, false).Apply(score);

        Assert.True(result.Success, result.Message);
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.Equal((Duration.Half, 1, false, 2880.0), (beat.Duration, (int)beat.Dots, beat.IsEmpty, beat.PlaybackDuration));
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
        EditTestHelper.AssertUndoRestoresBytes(WholeBarAboveDottedHalf(isEmptySpace), new SetStavesCommand(0, false));
    }

    [Fact]
    public void OneStaff_WithNotesInVoiceThreeOfTheLowerStaff_AboveAnEmptyVoiceTwo_IsRefused_AndTheSongStays()
    {
        var score = Song();
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        var lower = score.Tracks[0].Staves[1];
        Assert.True(new AddVoiceCommand(new BeatPosition(0, 1, 0, 0, 0), 1).Apply(score).Success);
        Assert.True(new AddVoiceCommand(new BeatPosition(0, 1, 0, 0, 0), 1).Apply(score).Success);
        var secondVoice = lower.Bars[0].Voices[1];
        secondVoice.Beats.Clear();
        secondVoice.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Quarter });
        lower.Bars[0].Voices[2].Beats[0].AddNote(new Note { Octave = 3, Tone = 4 });
        AddVoiceCommand.Finish([lower.Bars[0]]);
        var before = EditTestHelper.SavedContent(score);

        var refused = new SetStavesCommand(0, false).Apply(score);

        Assert.False(refused.Success);
        Assert.Equal("Bar 1 has other beats in the two staves, so they cannot be put in one staff.", refused.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(2, score.Tracks[0].Staves.Count);
    }

    private static Score PianoWithLowerStaffMarks()
    {
        var score = Song();
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        var lower = score.Tracks[0].Staves[1];
        var beat = lower.Bars[0].Voices[0].Beats[2];
        beat.Text = "Softly";
        lower.AddChord("am", new Chord { Name = "Am" });
        beat.ChordId = "am";
        beat.Lyrics = ["la"];
        beat.Dynamics = DynamicValue.PP;
        lower.Bars[0].SustainPedals.Add(new SustainPedalMarker { Bar = lower.Bars[0], PedalType = SustainPedalMarkerType.Down, RatioPosition = 0 });
        return score;
    }

    private static void AssertMarksOnTheUpperStaff(Score score)
    {
        var upper = score.Tracks[0].Staves[0];
        var beat = upper.Bars[0].Voices[0].Beats[2];
        Assert.Equal("Softly", beat.Text);
        Assert.Equal("Am", beat.Chord!.Name);
        Assert.Equal(["la"], beat.Lyrics!);
        Assert.Equal(DynamicValue.PP, beat.Dynamics);
        Assert.NotEmpty(upper.Bars[0].SustainPedals);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MarksOfTheLowerStaff_MoveUp_AndUndoGivesTheSameSong(bool isSplitAgain)
    {
        var score = PianoWithLowerStaffMarks();
        var before = EditTestHelper.SavedContent(score);
        var command = new SetStavesCommand(0, isSplitAgain, 72);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("not kept", result.Message, StringComparison.Ordinal);
        AssertMarksOnTheUpperStaff(score);
        AssertMarksOnTheUpperStaff(TestSongs.RoundTrip(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TwoTextsAtOneBeat_KeepTheUpperOne_AndNameTheBar()
    {
        var score = PianoWithLowerStaffMarks();
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].Text = "Loudly";

        var result = new SetStavesCommand(0, false).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("the upper staff has its own: bar 1.", result.Message, StringComparison.Ordinal);
        Assert.Equal("Loudly", score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].Text);
    }

    [Theory]
    [InlineData(":4 d5{gr} (c5 c3) e4 g2 b4 |")]
    [InlineData(":4 d3{gr} (c5 c3) e4 g2 b4 |")]
    [InlineData(":4 (d5 d3){gr} (c5 c3) e4 g2 b4 |")]
    [InlineData(":4 e5{gr} (d5 d3){gr} (c5 c3) e4 g2 b4 |")]
    [InlineData(":4 c5 e4 g2 b4 | d5{gr} c3 e4 g2 b4 |")]
    public void TwoStavesThenOneStaff_GivesTheSameGraceNotesAndStarts_AndUndoAndRedoGiveTheSameSong(string bars)
    {
        var score = Song(Header + "\\track \"Piano\" \\instrument 0 " + bars);
        string read = Read(score);
        var sounding = Sounding(score);
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        var split = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);

        var result = history.Do(new SetStavesCommand(0, false));

        Assert.True(result.Success, result.Message);
        Assert.Equal(read, Read(score));
        Assert.Equal(sounding, Sounding(score));
        var merged = EditTestHelper.SavedContent(score);
        history.Undo();
        Assert.Equal(split, EditTestHelper.SavedContent(score));
        history.Redo();
        Assert.Equal(merged, EditTestHelper.SavedContent(score));
        Assert.True(history.Do(new SetStavesCommand(0, true, 72)).Success);
        Assert.Equal(sounding, Sounding(score));
    }

    private const string PianoWithSoundBars = Header + "\\track \"Piano\" \\instrument 0 :4 c5 c3 e5 e3 | c5 c3 e5 e3 |";

    private static List<int> ProgramsOf(Score score) =>
        [.. MidiFile.Read(new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score))).GetTrackChunks()
            .SelectMany(chunk => chunk.Events).OfType<ProgramChangeEvent>().Select(change => (int)(byte)change.ProgramNumber).Distinct().Order()];

    private static List<Automation> Sounds(Score score, int staff, int bar) =>
        [.. score.Tracks[0].Staves[staff].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Automations).Where(mark => mark.Type == AutomationType.Instrument)];

    [Fact]
    public void TwoStaves_LeaveTheSoundMarksOnTheUpperStaff_SoANewSoundIsTheOnlyOnePlayed()
    {
        var score = Song(PianoWithSoundBars);
        Assert.True(new SetSoundChangeCommand(0, 1, 19).Apply(score).Success);
        EditTestHelper.AssertUndoRestoresBytes(score, new SetStavesCommand(0, true));

        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);

        Assert.Empty(Sounds(score, 1, 0));
        Assert.Empty(Sounds(score, 1, 1));
        Assert.True(new ChangeSoundCommand(0, 40).Apply(score).Success);
        Assert.Equal([19, 40], ProgramsOf(score));
        Assert.Equal([19, 40], ProgramsOf(TestSongs.RoundTrip(score)));
        Assert.True(new RemoveSoundChangeCommand(0, 1).Apply(score).Success);
        Assert.Equal([40], ProgramsOf(score));
    }

    [Fact]
    public void TwoStaves_ASoundChangeOnALowGraceNote_StaysAtItsBar()
    {
        var score = Song(Header + "\\track \"Piano\" \\instrument 0 :4 c5 c3 e5 e3 | c3{gr} c5 c3 e5 e3 |");
        Assert.True(new SetSoundChangeCommand(0, 1, 19).Apply(score).Success);

        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);

        Assert.Equal(19, Assert.Single(Sounds(score, 0, 1)).Value);
        Assert.Empty(Sounds(score, 1, 1));
    }

    [Fact]
    public void ABarWithTwoSoundMarks_IsChangedAndCleared_AsOne()
    {
        var score = Song(PianoWithSoundBars);
        var first = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0];
        first.Automations.Add(Automation.BuildInstrumentAutomation(false, 0, 19));
        first.Automations.Add(Automation.BuildInstrumentAutomation(false, 0, 19));
        var change = new SetSoundChangeCommand(0, 1, 40);

        Assert.True(change.Apply(score).Success);
        Assert.Equal([40.0, 40.0], Sounds(score, 0, 1).Select(mark => mark.Value));
        change.Undo(score);
        Assert.Equal([19.0, 19.0], Sounds(score, 0, 1).Select(mark => mark.Value));
        var remove = new RemoveSoundChangeCommand(0, 1);
        Assert.True(remove.Apply(score).Success);
        Assert.Empty(Sounds(score, 0, 1));
        remove.Undo(score);
        Assert.Equal(2, Sounds(score, 0, 1).Count);
    }
    private const string PianoWithStrings = Header + "\\track \"Piano\" \\instrument 0 \\tuning E4 B3 G3 D3 A2 E2 :4 (8.1 3.5) 0.1 3.6 7.1 |";

    private static void AssertNoStrings(Score score) =>
        Assert.All(score.Tracks[0].Staves, staff => Assert.Equal((false, false), (staff.IsStringed, staff.ShowTablature)));

    [Fact]
    public void APianoWithStrings_GetsTwoStaves_ItsTabGoes_EveryNoteSoundsTheSame_AndUndoBringsTheStringsBack()
    {
        var score = Song(PianoWithStrings);
        var sounding = Sounding(score);
        EditTestHelper.AssertUndoRestoresBytes(score, new SetStavesCommand(0, true));

        var result = new SetStavesCommand(0, true).Apply(score);

        Assert.True(result.Success, result.Message);
        AssertNoStrings(score);
        Assert.Equal("G2 C5 E4 r B4 || F4 C3 r G2 r", Read(score));
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void OneStaff_OfATwoStaffTrackWithStrings_PutsTheNotesTogether_AndUndoBringsTheStringsBack()
    {
        var score = Song(Header + "\\track \"Organ\" \\instrument 16 \\staff{score} \\tuning E4 B3 G3 D3 A2 E2 :4 8.1 0.1 3.1 7.1 | \\staff{score} \\tuning E4 B3 G3 D3 A2 E2 :4 3.5 3.6 3.6 3.6 |");
        Assert.Equal(2, score.Tracks[0].Staves.Count);
        var sounding = Sounding(score);
        EditTestHelper.AssertUndoRestoresBytes(score, new SetStavesCommand(0, false));

        var result = new SetStavesCommand(0, false).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Single(score.Tracks[0].Staves);
        AssertNoStrings(score);
        Assert.Equal(sounding, Sounding(score));
    }

    [Fact]
    public void ATwoStaffPiano_ThatGotAStringsSound_GoesBackToOneStaff_AndUndoBringsBothBack()
    {
        var score = Song();
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        Assert.True(new ChangeSoundCommand(0, 48).Apply(score).Success);
        var sounding = Sounding(score);
        EditTestHelper.AssertUndoRestoresBytes(score, new SetStavesCommand(0, false));

        var result = new SetStavesCommand(0, false).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Single(score.Tracks[0].Staves);
        Assert.Equal(sounding, Sounding(score));
    }

    [Fact]
    public void ASynthPad_CanGetTwoStaves_AndAFluteStillCannot()
    {
        var pad = Song(Header + "\\track \"Pad\" \\instrument 88 \\tuning E4 B3 G3 D3 A2 E2 :4 8.1 3.5 3.6 7.1 |");
        var flute = Song(Header + "\\track \"Flute\" \\instrument 73 :4 c5 c3 e4 g2 |");

        var onPad = new SetStavesCommand(0, true).Apply(pad);
        var onFlute = new SetStavesCommand(0, true).Apply(flute);

        Assert.True(onPad.Success, onPad.Message);
        Assert.Equal(2, pad.Tracks[0].Staves.Count);
        Assert.False(onFlute.Success);
        Assert.Contains("keyboard track", onFlute.Message);
        Assert.Single(flute.Tracks[0].Staves);
    }

    // A .gp5 song whose only track has a piano sound: the builder gives every channel a guitar (25), so the first one is changed in the bytes.
    private static byte[] OldPianoFile()
    {
        var song = new OldSongBuilder { Tracks = [new TestTrack("Piano")] };
        byte[] bytes = song.Build([[new TestBeat { Notes = [new TestNote(1, 3), new TestNote(5, 8)] }, new TestBeat { Notes = [new TestNote(6, 0)] }, new TestBeat(), new TestBeat()]]);
        byte[] firstChannel = [25, 0, 0, 0, 104, 64];
        bytes[bytes.AsSpan().IndexOf(firstChannel)] = 0;
        return bytes;
    }

    private static List<(int String, int Fret)> Places(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => ((int)note.String, (int)note.Fret))];

    [Theory]
    [InlineData(".gp")]
    [InlineData(".gp5")]
    public void APianoFromAFile_GetsTwoStaves_KeepsThemInASave_AndUndoBringsStringsFretsAndTabBack(string fileType)
    {
        byte[] bytes = fileType == ".gp5" ? OldPianoFile() : TestSongs.ToGuitarProBytes(Song(PianoWithStrings));
        var score = ScoreReader.Load(bytes);
        var staff = score.Tracks[0].Staves[0];
        Assert.Equal((0, 6), ((int)score.Tracks[0].PlaybackInfo.Program, staff.Tuning.Count));
        var sounding = Sounding(score);
        var places = Places(score);
        bool showedTab = staff.ShowTablature;
        var history = new EditHistory(score);

        var result = history.Do(new SetStavesCommand(0, true));

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("left out", result.Message);
        AssertNoStrings(score);
        Assert.Equal(sounding, Sounding(score));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(2, reopened.Tracks[0].Staves.Count);
        Assert.Equal(sounding, Sounding(reopened));
        Assert.True(history.Undo().Success);
        Assert.Equal(places, Places(score));
        Assert.Equal((6, showedTab), (score.Tracks[0].Staves[0].Tuning.Count, score.Tracks[0].Staves[0].ShowTablature));
    }

    [Fact]
    public void MarksThatNeedStrings_AreNamed_AHarmonicKeepsTheHeightItSounded_AndUndoBringsThemBack()
    {
        var score = Song(Header + "\\track \"Piano\" \\instrument 0 \\tuning E4 B3 G3 D3 A2 E2 :4 7.6{nh} 3.5{h} 5.5 3.3{ss} | 5.3 r r r |");
        EditTestHelper.AssertUndoRestoresBytes(score, new SetStavesCommand(0, true));

        var result = new SetStavesCommand(0, true).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.EndsWith(" A track without strings cannot hold them, so these marks were left out: 1 harmonic, 1 hammer-on or pull-off, 1 slide.", result.Message);
        Assert.Contains("0@0:59:960", Sounding(score));
    }

    private const string RingingSixteenths = Header
        + "\\track \"Piano\" \\instrument 0 :16 c5{lr} c3{lr} d5{lr} d3{lr} e5{lr} e3{lr} f5{lr} f3{lr} g5{lr} g3{lr} a5{lr} a3{lr} b5{lr} b3{lr} c6{lr} c2{lr} |";

    /// <summary>As <see cref="Read"/>, with "t" before a held note.</summary>
    private static string Ties(Score score) => string.Join(" || ", score.Tracks[0].Staves.Select(staff =>
        string.Join(" | ", staff.Bars.Select(bar => string.Join(" ", bar.Voices[0].Beats.Select(beat => beat.Notes.Count == 0 ? "r" : string.Join("+",
            beat.Notes.OrderBy(note => note.RealValue).Select(note => (note.IsTieDestination ? "t" : "") + NoteNames.ToName((int)note.RealValue)))))))));

    private static byte[] Midi(Score score) => Core.Export.MidiWriter.ToBytes(score);

    [Fact]
    public void OneStaff_TakesTheHeldRingingNotesOfTheSplitAway_AndUndoGivesTheOldBytes()
    {
        var score = Song(RingingSixteenths);
        string ties = Ties(score);
        byte[] midi = Midi(score);
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        Assert.Contains("tC5", Ties(score));
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new SetStavesCommand(0, false)).Success);

        Assert.Equal(ties, Ties(score));
        Assert.Equal(midi, Midi(score));
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TwoStavesAtAnotherPitch_GivesTheSameAsThatSplitAlone_AndUndoGivesTheOldBytes()
    {
        var direct = Song(RingingSixteenths);
        Assert.True(new SetStavesCommand(0, true, 72).Apply(direct).Success);
        var score = Song(RingingSixteenths);
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new SetStavesCommand(0, true, 72)).Success);

        Assert.Equal(Ties(direct), Ties(score));
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void OneStaff_KeepsAHeldNoteThatEndsBeforeItsRingWould()
    {
        var score = Song(Header + "\\track \"Piano\" \\instrument 0 :4 c5{lr} (c3 c5{t lr}) c3 c3 |");
        string ties = Ties(score);
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);

        Assert.True(new SetStavesCommand(0, false).Apply(score).Success);

        Assert.Equal(ties, Ties(score));
        Assert.Contains("tC5", ties);
    }

    private static string UpperAndLowerClefs(Score score) =>
        string.Join(" / ", score.Tracks[0].Staves.Select(staff => string.Join(" ", staff.Bars.Select(bar => bar.Clef))));

    [Fact]
    public void APianoTrackInTheBassClef_GetsATrebleClefAbove_AndUndoGivesTheOldClefs()
    {
        var score = Song();
        Assert.True(new SetClefCommand(0, 0, Clef.F4, Ottavia.Regular).Apply(score).Success);
        var split = new SetStavesCommand(0, true);

        Assert.True(split.Apply(score).Success);

        Assert.Equal("G2 G2 / F4 F4", UpperAndLowerClefs(score));
        split.Undo(score);
        Assert.Equal("F4 F4", UpperAndLowerClefs(score));
    }

    [Fact]
    public void ATrackWithTwoStaves_KeepsABassClefOfItsUpperStaff_WhenItIsSplitAgain()
    {
        var score = Song();
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        score.Tracks[0].Staves[0].Bars[0].Clef = Clef.F4;

        Assert.True(new SetStavesCommand(0, true, 62).Apply(score).Success);

        Assert.Equal("F4 G2 / F4 F4", UpperAndLowerClefs(score));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATrackWithThreeStaves_IsRefusedForBothChoices(bool isDouble)
    {
        const string staff = "\\staff{score} \\tuning piano :4 c4 r r r | ";
        var score = Song("\\title \"P\" . \\track \"Organ\" \\instrument 16 " + staff + staff + staff);
        Assert.Equal(3, score.Tracks[0].Staves.Count);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        var result = history.Do(new SetStavesCommand(0, isDouble));

        Assert.False(result.Success);
        Assert.Equal("Organ has 3 staves. Double staff works on a track with one or two.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.False(history.Undo().Success);
    }
}
