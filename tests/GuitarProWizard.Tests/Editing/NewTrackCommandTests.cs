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
}
