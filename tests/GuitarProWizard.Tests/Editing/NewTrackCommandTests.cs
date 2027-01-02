using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class NewTrackCommandTests
{
    private const string Header = "\\title \"T\" . ";
    private const string DropDGuitar = Header + "\\track \"Lead\" \\instrument 29 \\tuning E4 B3 G3 D3 A2 D2 :4 0.6 2.6 (3.5 5.4) 7.3 | :8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6 | :4 3.6 3.6 3.6 3.6 |";

    private static List<SelectedItem> Beats(int bar, params int[] beats) => [.. beats.Select(beat => new SelectedItem(new BeatPosition(0, 0, bar, 0, beat), null))];

    /// <summary>The bar's first voice: the note values ("pitch" per note, "+" between chord notes) or "r" for a rest, with the written length of each beat.</summary>
    private static List<string> Voice(Track track, int bar) =>
        [.. track.Staves[0].Bars[bar].Voices[0].Beats.Select(beat => (beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => (int)note.RealValue))) + "/" + (int)beat.Duration)];

    [Fact]
    public void TheSelectedNotesAreCopiedToANewTrack_SameSoundTuningAndBars_EveryOtherBeatARest()
    {
        var score = TestSongs.FromAlphaTex(DropDGuitar);
        var source = score.Tracks[0];

        Assert.True(new NewTrackCommand(Beats(1, 1, 2)).Apply(score).Success);

        Assert.Equal(2, score.Tracks.Count);
        var copy = score.Tracks[1];
        Assert.Equal("Lead copy", copy.Name);
        Assert.Equal(source.PlaybackInfo.Program, copy.PlaybackInfo.Program);
        Assert.Equal(source.Staves[0].StringTuning.Tunings, copy.Staves[0].StringTuning.Tunings);
        Assert.Equal(source.Staves[0].Bars.Count, copy.Staves[0].Bars.Count);
        Assert.Equal(["r/1"], Voice(copy, 0));
        Assert.Equal(["r/8", $"{(int)source.Staves[0].Bars[1].Voices[0].Beats[1].Notes[0].RealValue}/8", $"{(int)source.Staves[0].Bars[1].Voices[0].Beats[2].Notes[0].RealValue}/8", "r/8", "r/8", "r/8", "r/8", "r/8"], Voice(copy, 1));
        Assert.Equal(["r/1"], Voice(copy, 2));
        var copied = ScoreFacts.AllNotes(score).Where(note => note.Beat.Voice.Bar.Staff.Track == copy).ToList();
        Assert.Equal([(2d, 1d), (3d, 1d)], copied.Select(note => (note.Fret, note.String)));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void AChordKeepsOnlyItsSelectedNote_AndTheMidiValuesAndLengthsGoWithTheNote()
    {
        var score = TestSongs.FromAlphaTex(DropDGuitar);
        var chordNote = ScoreFacts.AllNotes(score).Single(note => note.Fret == 5 && note.String == 3);
        NotePerformances.Set(chordNote, new NotePerformance(Velocity: 77));

        Assert.True(new NewTrackCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 2), (int)chordNote.String)]).Apply(score).Success);

        var copied = ScoreFacts.AllNotes(score).Where(note => note.Beat.Voice.Bar.Staff.Track == score.Tracks[1]).ToList();
        var single = Assert.Single(copied);
        Assert.Equal((5d, 3d, chordNote.RealValue), (single.Fret, single.String, single.RealValue));
        Assert.Equal(77, NotePerformances.Get(single)!.Velocity);
        Assert.Equal(["r/4", "r/4", $"{(int)chordNote.RealValue}/4", "r/4"], Voice(score.Tracks[1], 0));
    }

    [Fact]
    public void ASecondCopy_TakesTheNextFreeName()
    {
        var score = TestSongs.FromAlphaTex(DropDGuitar);

        Assert.True(new NewTrackCommand(Beats(1, 1)).Apply(score).Success);
        Assert.True(new NewTrackCommand(Beats(1, 1)).Apply(score).Success);

        Assert.Equal(["Lead", "Lead copy", "Lead copy 2"], score.Tracks.Select(track => track.Name));
    }

    [Fact]
    public void EachSelectedTrackGetsItsOwnNewTrack()
    {
        var score = TestSongs.FromAlphaTex(DropDGuitar + " \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :1 0.4 | 1.4 | 2.4 |");
        var both = new List<SelectedItem> { new(new BeatPosition(0, 0, 0, 0, 0), null), new(new BeatPosition(1, 0, 0, 0, 0), null) };

        Assert.True(new NewTrackCommand(both).Apply(score).Success);

        Assert.Equal(["Lead", "Bass", "Lead copy", "Bass copy"], score.Tracks.Select(track => track.Name));
        Assert.Equal(4, score.Tracks[3].Staves[0].StringTuning.Tunings.Count);
        Assert.Equal(33, (int)score.Tracks[3].PlaybackInfo.Program);
        Assert.Equal(["38/4", "r/4", "r/4", "r/4"], Voice(score.Tracks[2], 0));
        Assert.Equal(["28/1"], Voice(score.Tracks[3], 0));
    }

    [Fact]
    public void UndoTakesTheNewTrackOutAndRestoresTheSongExactly_AndNothingIsSelectedRefuses()
    {
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(DropDGuitar), new NewTrackCommand(Beats(0, 0, 1, 2, 3)));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(DropDGuitar), new NewTrackCommand(Beats(0, 0, 1, 2, 3)));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(DropDGuitar), new NewTrackCommand(Beats(1, 0, 1)));

        var score = TestSongs.FromAlphaTex(DropDGuitar);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);
        Assert.True(history.Do(new NewTrackCommand(Beats(0, 0, 1))).Success);
        Assert.Equal(1, history.UndoSteps);
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Single(score.Tracks);
        Assert.False(new NewTrackCommand([]).Apply(score).Success);
    }

    [Fact]
    public void AMainNoteSelectedWithoutItsGraceNote_GetsNoGraceBeatInTheNewTrack()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 0.6 2.6 1.6.8{gr} 3.6.4 0.6 |");

        Assert.True(new NewTrackCommand(Beats(0, 3)).Apply(score).Success);

        var beats = score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats;
        Assert.DoesNotContain(beats, beat => beat.GraceType != GraceType.None);
        Assert.Equal(4, beats.Count);
    }
    [Fact]
    public void ABeatThatIsNotSelected_BecomesAPlainRest_ThatKeepsItsSoundChange()
    {
        var score = TestSongs.FromAlphaTex(DropDGuitar);
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        beats[0].Text = "Solo";
        beats[0].Lyrics = ["la"];
        beats[0].Crescendo = CrescendoType.Crescendo;
        beats[1].Automations.Add(Automation.BuildInstrumentAutomation(false, 0, 30));

        Assert.True(new NewTrackCommand(Beats(0, 2)).Apply(score).Success);

        var copy = score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal((null, null, CrescendoType.None), (copy[0].Text, copy[0].Lyrics, copy[0].Crescendo));
        Assert.Contains(copy[1].Automations, change => change.Type == AutomationType.Instrument && change.Value == 30);
        Assert.Equal(("Solo", CrescendoType.Crescendo), (beats[0].Text, beats[0].Crescendo));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void AGraceNoteThatIsNotSelected_LeavesNoBeat_AndNoText()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"Lead\" \\instrument 29 :4 3.6 7.6{gr} 5.6 3.6 3.6 |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        beats[1].Text = "slide up";

        Assert.True(new NewTrackCommand(Beats(0, 3)).Apply(score).Success);

        var copy = score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(4, copy.Count);
        Assert.All(copy, beat => Assert.Null(beat.Text));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    /// <summary>The first note of the beat is held from the note before it, and linked to it.</summary>
    private static bool IsHeld(Track track, int bar, int beat) => FirstNote(track, bar, beat) is { IsTieDestination: true, TieOrigin: not null };

    private static SelectedItem One(int bar, int beat) => Beats(bar, beat)[0];

    [Theory]
    [InlineData(":4 5.3 -.3 1.1 1.1", 0, 1)]
    [InlineData(":4 1.1 1.1 1.1 5.3 | -.3 1.1 1.1 1.1", 1, 0)]
    public void ATieWithBothNotesSelected_StaysATie_AfterASaveToo_AndUndoAndRedoGiveTheSameSong(string bars, int bar, int beat)
    {
        string song = $"{Header}{bars} |";
        var first = bar == 0 ? One(0, 0) : One(0, 3);
        var command = new NewTrackCommand([first, One(bar, beat)]);
        var score = TestSongs.FromAlphaTex(song);

        Assert.True(command.Apply(score).Success);

        Assert.True(IsHeld(score.Tracks[1], bar, beat));
        Assert.True(IsHeld(TestSongs.RoundTrip(score).Tracks[1], bar, beat));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new NewTrackCommand([first, One(bar, beat)]));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(song), new NewTrackCommand([first, One(bar, beat)]));
    }

    [Fact]
    public void ATieOverThreeBars_StaysATie()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 1.1 1.1 1.1 5.3 | :1 -.3 | :4 -.3 1.1 1.1 1.1 |");

        Assert.True(new NewTrackCommand([One(0, 3), One(1, 0), One(2, 0)]).Apply(score).Success);

        Assert.True(IsHeld(score.Tracks[1], 1, 0));
        Assert.True(IsHeld(score.Tracks[1], 2, 0));
    }

    [Fact]
    public void AHeldNoteWhoseBeginningIsNotSelected_IsStruck()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 1.1 1.1 1.1 5.3 | -.3 1.1 1.1 1.1 |");

        Assert.True(new NewTrackCommand([One(1, 0)]).Apply(score).Success);

        var copy = FirstNote(score.Tracks[1], 1, 0);
        Assert.False(copy.IsTieDestination);
        Assert.Equal(5, copy.Fret);
    }

    [Fact]
    public void OfAHeldChordOneNoteSelected_OnlyThatOneIsCopied_AndStaysHeld()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 1.1 1.1 1.1 (5.3 5.4) | (-.3 -.4) 1.1 1.1 1.1 |");
        int key = Selection.NoteKey(FirstNote(score.Tracks[0], 0, 3));
        var places = new[] { new BeatPosition(0, 0, 0, 0, 3), new BeatPosition(0, 0, 1, 0, 0) };

        Assert.True(new NewTrackCommand([.. places.Select(place => new SelectedItem(place, key))]).Apply(score).Success);

        Assert.Single(score.Tracks[1].Staves[0].Bars[1].Voices[0].Beats[0].Notes);
        Assert.True(IsHeld(score.Tracks[1], 1, 0));
    }

    private const string DroppedOne = "Dropped 1 slide or hammer-on that lost its next note.";

    private static bool IsJoined(Note note) => note.IsHammerPullOrigin || note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;

    private static Note FirstNote(Track track, int bar, int beat) => track.Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    [Theory]
    [InlineData("5.3{h} 7.3 r r | r.1 | :4 9.3 r r r", 2, 0)]
    [InlineData("9.3{h} 7.3 r r | r.1 | :4 5.3 r r r", 2, 0)]
    [InlineData("5.3{sl} 7.3 r r | r.1 | :4 9.3 r r r", 2, 0)]
    [InlineData("5.3{ss} 7.3 r r | r.1 | :4 9.3 r r r", 2, 0)]
    [InlineData("5.3{h} 7.3 9.3 r", 0, 2)]
    [InlineData("5.3{sl} 7.3 9.3 r", 0, 2)]
    public void AJoinToANoteThatIsNotCopied_IsDroppedAndSaid_TheSongSaves_AndUndoGivesTheOldBytes(string bars, int secondBar, int secondBeat)
    {
        using var folder = new TempFolder("newtrackjoins");
        var score = TestSongs.FromAlphaTex($"{Header}:4 {bars} |");
        var before = EditTestHelper.SavedContent(score);
        var command = new NewTrackCommand([.. Beats(0, 0), .. Beats(secondBar, secondBeat)]);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(DroppedOne, result.Message);
        Assert.False(IsJoined(FirstNote(score.Tracks[1], 0, 0)));
        Assert.True(IsJoined(FirstNote(score.Tracks[0], 0, 0)));
        Assert.Equal("", new SongSaver(isDemo: false).Save(score, Path.Combine(folder.Path, "song.gp"), null, out _));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AJoinIntoTheNextBar_GoesWithTheUnchosenNote_AndSoDoesOneNoteOfAChord()
    {
        var nextBar = TestSongs.FromAlphaTex(Header + ":4 r r r 5.3{h} | 7.3 r r r |");
        var chord = TestSongs.FromAlphaTex(Header + ":4 (5.3{h} 2.6) (7.3 3.6) r r |");

        Assert.Equal(DroppedOne, new NewTrackCommand(Beats(0, 3)).Apply(nextBar).Message);
        Assert.Equal(DroppedOne, new NewTrackCommand([.. Beats(0, 0), new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), 1)]).Apply(chord).Message);

        Assert.False(IsJoined(FirstNote(nextBar.Tracks[1], 0, 3)));
        Assert.DoesNotContain(chord.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Notes, IsJoined);
    }

    [Theory]
    [InlineData("5.3{h} 7.3 r r", 0, 1, true)]
    [InlineData("5.3{sl} 7.3 r r", 0, 1, true)]
    [InlineData("5.3{sod} 7.3 r r", 0, 0, false)]
    [InlineData("5.3{h} 7.3 r r", 1, 1, false)]
    [InlineData("5.3{sib} 7.3 r r", 0, 0, false)]
    public void BothNotesKeepTheMark_ASlideOutStays_AndNothingIsSaid(string bar, int firstBeat, int lastBeat, bool isJoined)
    {
        var score = TestSongs.FromAlphaTex($"{Header}:4 {bar} |");

        var result = new NewTrackCommand(Beats(0, firstBeat, lastBeat)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        var copy = FirstNote(score.Tracks[1], 0, firstBeat);
        Assert.Equal(isJoined, IsJoined(copy));
        Assert.Equal(FirstNote(score.Tracks[0], 0, firstBeat).SlideOutType, copy.SlideOutType);
        Assert.Equal(FirstNote(score.Tracks[0], 0, firstBeat).SlideInType, copy.SlideInType);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public void ATrackWithTwoStaves_IsRefusedWithTheSentenceAboutStaves(int firstStaff, int lastStaff)
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"Grand\" \\instrument 0 \\staff{score} \\tuning E4 B3 G3 D3 A2 E2 :4 0.1 r r r | \\staff{score} \\tuning E4 B3 G3 D3 A2 E2 :4 0.6 r r r |");
        var items = new List<SelectedItem> { new(new BeatPosition(0, lastStaff, 0, 0, 0), null) };
        if (firstStaff != lastStaff)
        {
            items.Add(new SelectedItem(new BeatPosition(0, firstStaff, 0, 0, 0), null));
        }

        var result = new NewTrackCommand(items).Apply(score);

        Assert.Equal(lastStaff == 0 ? "" : "New track copies only the upper staff of a track. Select notes of the upper staff only.", result.Message);
        Assert.Equal(lastStaff == 0 ? 2 : 1, score.Tracks.Count);
    }

    [Fact]
    public void ASelectionInTheSecondVoice_KeepsTheSentenceAboutVoices()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\voice :4 7.5 7.5 7.5 7.5 | r.1 |");

        var result = new NewTrackCommand([new SelectedItem(new BeatPosition(0, 0, 0, 1, 0), null)]).Apply(score);

        Assert.Equal("Only the first voice of a track can be copied to a new track.", result.Message);
    }

    [Fact]
    public void EveryBarOfTheNewTrackHasTheClefAndOctaveSignOfTheSource_AndItShowsTheSameStaves()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 " + string.Concat(Enumerable.Repeat(":4 0.4 1.4 2.4 3.4 | ", 12)));
        var staff = score.Tracks[0].Staves[0];
        foreach (var bar in staff.Bars)
        {
            (bar.Clef, bar.ClefOttava) = bar.Index < 5 ? (Clef.F4, Ottavia.Regular) : (Clef.C4, Ottavia._8vb);
        }

        (staff.ShowTablature, staff.ShowStandardNotation) = (true, false);
        var items = Enumerable.Range(4, 4).Select(bar => new SelectedItem(new BeatPosition(0, 0, bar, 0, 0), null)).ToList();

        var command = new NewTrackCommand(items);
        Assert.True(command.Apply(score).Success);

        var copy = score.Tracks[1].Staves[0];
        Assert.Equal(staff.Bars.Select(bar => (bar.Clef, bar.ClefOttava)), copy.Bars.Select(bar => (bar.Clef, bar.ClefOttava)));
        Assert.Equal((true, false), (copy.ShowTablature, copy.ShowStandardNotation));
        command.Undo(score);
        Assert.Single(score.Tracks);
    }

    /// <summary>A riff in bar 1, then bars with a percent sign, which hold no notes of their own.</summary>
    private static Score Repeated(params SimileMark[] marks)
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"G\" :4 3.6 5.6 7.6 8.6" + string.Concat(marks.Select(_ => " | r.1")) + " |");
        var bars = score.Tracks[0].Staves[0].Bars;
        for (int index = 0; index < marks.Length; index++)
        {
            var bar = bars[index + 1];
            bar.Voices[0].Beats[0].IsEmpty = true;
            bar.SimileMark = marks[index];
            BarRules.Finish([bar]);
        }

        return score;
    }

    [Fact]
    public void BarsWithAPercentSign_AreCopiedAsTheNotesTheyPlay()
    {
        var score = Repeated(SimileMark.Simple, SimileMark.Simple);
        List<SelectedItem> selected = [.. Beats(0, 0, 1, 2, 3), .. Beats(1, 0), .. Beats(2, 0)];

        Assert.True(new NewTrackCommand(selected).Apply(score).Success);

        var copy = score.Tracks[1];
        Assert.Equal(Voice(score.Tracks[0], 0), Voice(copy, 1));
        Assert.Equal(Voice(score.Tracks[0], 0), Voice(copy, 2));
        Assert.All(copy.Staves[0].Bars, bar => Assert.Equal(SimileMark.None, bar.SimileMark));
        EditTestHelper.AssertUndoRestoresBytes(Repeated(SimileMark.Simple, SimileMark.Simple), new NewTrackCommand(selected));
    }

    [Fact]
    public void ASelectionThatBeginsOnABarOfATwoBarSign_HasItsNotes()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"G\" :4 3.6 5.6 7.6 8.6 | 1.6 2.6 3.6 4.6 | r.1 | r.1 |");
        foreach (var (index, mark) in new[] { (2, SimileMark.FirstOfDouble), (3, SimileMark.SecondOfDouble) })
        {
            var bar = score.Tracks[0].Staves[0].Bars[index];
            bar.Voices[0].Beats[0].IsEmpty = true;
            bar.SimileMark = mark;
            BarRules.Finish([bar]);
        }

        Assert.True(new NewTrackCommand(Beats(3, 0)).Apply(score).Success);

        Assert.Equal(Voice(score.Tracks[0], 1), Voice(score.Tracks[1], 3));
    }

    private const string Named = Header + "\\track \"G\" :4 (0.5 2.4) 1.2 (3.6 2.5) r | (0.5 2.4) r r r |";

    private static void Name(Score score, int bar, int beat, string id, string name, bool showsBox)
    {
        var staff = score.Tracks[0].Staves[0];
        if (staff.Chords is null || !staff.Chords.Has(id))
        {
            var chord = new Chord { Name = name, FirstFret = 1, ShowDiagram = showsBox };
            foreach (int fret in new[] { -1, 1, 2, 2, 0, -1 })
            {
                chord.Strings.Add(fret);
            }

            staff.AddChord(id, chord);
        }

        staff.Bars[bar].Voices[0].Beats[beat].ChordId = id;
    }

    private static Score NamedSong()
    {
        var score = TestSongs.FromAlphaTex(Named);
        Name(score, 0, 0, "am", "Am", showsBox: true);
        Name(score, 0, 1, "f", "F", showsBox: false);
        Name(score, 0, 2, "g", "G", showsBox: true);
        Name(score, 1, 0, "am", "Am", showsBox: true);
        return score;
    }

    // Both bars whole, but only one of the two notes of the third beat.
    private static List<SelectedItem> AllButOneNote(Score score)
    {
        var third = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2];
        return [.. Beats(0, 0, 1, 3), new SelectedItem(new BeatPosition(0, 0, 0, 0, 2), Selection.NoteKey(third.Notes[0])), .. Beats(1, 0, 1, 2, 3)];
    }

    private static string ChordsOf(Score score, int track) =>
        string.Join(",", score.Tracks[track].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
            .Select(beat => beat.Chord is { } chord ? $"{chord.Name}:{chord.ShowDiagram}:{string.Join('.', chord.Strings)}" : "-"));

    [Fact]
    public void ChordNamesAndBoxes_GoAlong_WhereAllNotesOfABeatAreCopied_AlsoAfterASave()
    {
        var score = NamedSong();

        Assert.True(new NewTrackCommand(AllButOneNote(score)).Apply(score).Success);

        const string Box = ":-1.1.2.2.0.-1";
        string expected = $"Am:True{Box},F:False{Box},-,-,Am:True{Box},-,-,-";
        Assert.Equal(expected, ChordsOf(score, 1));
        Assert.Equal(2, score.Tracks[1].Staves[0].Chords!.Count());
        Assert.Equal(expected, ChordsOf(TestSongs.RoundTrip(score), 1));
        EditTestHelper.AssertUndoRestoresBytes(NamedSong(), new NewTrackCommand(AllButOneNote(NamedSong())));
    }
}
