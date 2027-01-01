using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>Merge tracks as voices, Merge voices into chords, Split into tracks (voices, or a chord by pitch): kept by a Guitar Pro save, one undo step, every note at its time and pitch.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3VoiceTrackTests
{
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];

    private const string Header = "\\title \"T\" . ";
    private const string TrackA = "\\track \"A\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | ";
    private const string TrackB = "\\track \"B\" :4 5.5 6.5 7.5 8.5 | r r r r | ";
    private const string TwoTracks = Header + TrackA + TrackB;
    private const string OneTrack = Header + "\\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Score Song(string alphaTex) => TestSongs.FromAlphaTex(alphaTex);

    private static EditorScreen Open(Score score) => new(new EditorSong(score, "", SongPlace.New, [], []));

    private static SelectedItem Item(int track, int bar, int voice, int beat) => new(new BeatPosition(track, 0, bar, voice, beat), null);

    /// <summary>Every track, each bar: each voice that is not empty, as "its notes' frets (r for a rest beat)".</summary>
    private static string Read(Score score) => string.Join(" || ", score.Tracks.Select(track =>
        track.Name + ": " + string.Join(" / ", track.Staves[0].Bars.Select(bar =>
        {
            var voices = bar.Voices.Select((voice, index) => (voice, index)).Where(entry => !entry.voice.IsEmpty).Select(entry =>
                $"v{entry.index + 1} " + string.Join(",", entry.voice.Beats.Select(beat => beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => note.Fret)))));
            return string.Join(" ; ", voices);
        }))));

    /// <summary>What sounds, whatever track or voice holds it: bar, start in ticks, sounding pitch, length, sorted.</summary>
    private static List<string> Sounding(Score score) =>
        [.. score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat =>
            beat.Notes.Select(note => $"{beat.Voice.Bar.Index}@{Math.Round(beat.DisplayStart)}:{(int)note.RealValue}:{Math.Round(beat.DisplayDuration)}")).Order()];

    /// <summary>The song, saved and opened again, sounds the same, and its voices and tracks read the same.</summary>
    private static void AssertSavedAndReopened(Score score)
    {
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(Sounding(score), Sounding(reopened));
        Assert.Equal(Read(score), Read(reopened));
    }

    [Fact]
    public void MergeTracks_PutTheSecondTrackInVoiceTwo_EveryNoteSoundsAtTheSameTimeAndPitch_KeptByASave_AndUndoneByUndo()
    {
        var score = Song(TwoTracks);
        var sounding = Sounding(score);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MergeTracksAsVoicesCommand([0, 1]), Read);

        Assert.Equal("A: v1 5,6,7,8 ; v2 5,6,7,8 / v1 5,6,7,8", applied);
        Assert.True(new MergeTracksAsVoicesCommand([0, 1]).Apply(score).Success);
        Assert.Equal(sounding, Sounding(score));
        AssertSavedAndReopened(score);
        Assert.Equal("A", Assert.Single(score.Tracks).Name);
    }

    /// <summary>
    /// The joined track B names a chord box on a note and a name alone on a rest. With <paramref name="firstTrackUsesTheId"/> track A has another chord under the box's id.
    /// </summary>
    private static Score ChordSong(bool firstTrackUsesTheId)
    {
        var score = Song(Header + TrackA + "\\track \"B\" :4 5.5 6.5 7.5 8.5 | 5.5 r 7.5 8.5 |");
        var joined = score.Tracks[1].Staves[0];
        var box = new Chord { Name = "Am", FirstFret = 1 };
        foreach (double fret in new double[] { 0, 1, 2, 2, 0, -1 })
        {
            box.Strings.Add(fret);
        }

        joined.AddChord("1", box);
        joined.AddChord("2", new Chord { Name = "G7", ShowDiagram = false });
        joined.Bars[0].Voices[0].Beats[0].ChordId = "1";
        joined.Bars[1].Voices[0].Beats[1].ChordId = "2";
        if (firstTrackUsesTheId)
        {
            var first = score.Tracks[0].Staves[0];
            first.AddChord("1", new Chord { Name = "C", ShowDiagram = false });
            first.Bars[0].Voices[0].Beats[1].ChordId = "1";
        }

        return score;
    }

    /// <summary>Every beat with a chord id, whatever track holds it, as "bar@start=name" (no name when the id points to no chord).</summary>
    private static List<string> ChordNames(Score score) =>
        [.. score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .Where(beat => !string.IsNullOrEmpty(beat.ChordId))
            .Select(beat => $"{beat.Voice.Bar.Index + 1}@{Math.Round(beat.DisplayStart)}={beat.Chord?.Name}").Order()];

    private static void AssertDrawn(Score score)
    {
        using var screen = Open(score);
        screen.Draw().Dispose();
        Assert.Equal("", screen.DrawProblem);
    }

    private static List<string> ExpectedChordNames(bool firstTrackUsesTheId) =>
        firstTrackUsesTheId ? ["1@0=Am", "1@960=C", "2@960=G7"] : ["1@0=Am", "2@960=G7"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MergeTracks_KeepsTheChordNamesOfTheJoinedTrack_DrawnAndSaved_AndUndoneByUndo(bool firstTrackUsesTheId)
    {
        var score = ChordSong(firstTrackUsesTheId);
        var expected = ExpectedChordNames(firstTrackUsesTheId);
        Assert.Equal(expected, ChordNames(score));

        Assert.True(new MergeTracksAsVoicesCommand([0, 1]).Apply(score).Success);

        Assert.Equal(expected, ChordNames(score));
        AssertDrawn(score);
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(expected, ChordNames(reopened));
        Assert.True(reopened.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Chord!.Strings.Count > 0);
        AssertDrawn(reopened);
        EditTestHelper.AssertUndoRestoresBytes(ChordSong(firstTrackUsesTheId), new MergeTracksAsVoicesCommand([0, 1]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BatchMerge_KeepsTheChordNamesOfTheJoinedTrack(bool firstTrackUsesTheId)
    {
        var score = ChordSong(firstTrackUsesTheId);
        var merge = new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" };

        TrackOperationRunner.Apply(score, [merge], OperationTiming.BeforeSplit);

        Assert.Single(score.Tracks);
        var written = TestSongs.RoundTrip(score);
        Assert.Equal(ExpectedChordNames(firstTrackUsesTheId), ChordNames(written));
        AssertDrawn(written);
    }

    [Fact]
    public void MergeTracks_ANoteOfAnotherTuning_IsPutOnAStringOfTheFirstTrack_AtTheSamePitch()
    {
        var score = Song(TwoTracks);
        Assert.True(new SetTuningCommand(1, DropD, 0, TuningKeep.Frets).Apply(score).Success);
        var sounding = Sounding(score);

        var merged = new MergeTracksAsVoicesCommand([0, 1]).Apply(score);

        Assert.True(merged.Success, merged.Message);
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
    }

    private const string Piano = "\\track \"P\" \\instrument piano \\tuning piano :1 r | r | ";

    private static List<Note> NotesOf(Track track) =>
        [.. track.Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)];

    private static List<int> Heights(Track track) => [.. NotesOf(track).Select(note => (int)MusicReader.TieStart(note).RealValue)];

    private static Score PianoAndGuitar(string guitarBars)
    {
        var score = Song(Header + Piano + "\\track \"G\" " + guitarBars);
        Assert.False(score.Tracks[0].Staves[0].IsStringed);
        return score;
    }

    /// <summary>Merges the guitar into the empty piano track: same heights before, after and after a save; returns the message.</summary>
    private static string AssertStruckAtTheSameHeight(string guitarBars)
    {
        var score = PianoAndGuitar(guitarBars);
        var heights = Heights(score.Tracks[1]);

        var result = new MergeTracksAsVoicesCommand([0, 1]).Apply(score);

        Assert.True(result.Success, result.Message);
        var piano = Assert.Single(score.Tracks);
        Assert.Equal(heights, Heights(piano));
        Assert.Equal(heights, Heights(TestSongs.RoundTrip(score).Tracks[0]));
        Assert.All(NotesOf(piano), note => Assert.Equal(HarmonicType.None, note.HarmonicType));
        EditTestHelper.AssertUndoRestoresBytes(PianoAndGuitar(guitarBars), new MergeTracksAsVoicesCommand([0, 1]));
        return result.Message;
    }

    [Fact]
    public void MergeTracks_IntoAPiano_HarmonicsBecomePlainNotesAtTheHeightTheySounded()
    {
        string message = AssertStruckAtTheSameHeight(":4 3.5{ah 12} 5.6{nh} 12.6{nh} r | r r r r |");

        Assert.Equal("3 harmonics became plain notes at the height they sounded.", message);
    }

    [Fact]
    public void MergeTracks_IntoAPiano_ATiedHarmonicStaysTiedAndIsStruckOnce_AndABendStays()
    {
        const string guitar = ":4 r r 7.4{ah 12 b (0 4)} 5.3{ah 12} | -.3 r r r |";

        string message = AssertStruckAtTheSameHeight(guitar);

        Assert.Equal("2 harmonics became plain notes at the height they sounded.", message);
        var score = PianoAndGuitar(guitar);
        Assert.True(new MergeTracksAsVoicesCommand([0, 1]).Apply(score).Success);
        var notes = NotesOf(TestSongs.RoundTrip(score).Tracks[0]);
        Assert.True(notes[0].HasBend);
        Assert.True(notes[2].IsTieDestination);
    }

    private const string MarkedGuitar = ":8 5.6{sl} 7.6 5.5{ss} 7.5 5.4{h} 7.4 5.3{b (0 4)} 7.3{sod} | r |";

    private static Score MarkedSong()
    {
        var score = PianoAndGuitar(MarkedGuitar);
        NotesOf(score.Tracks[1])[6].ShowStringNumber = true;
        return score;
    }

    private static List<string> Marks(Score score) =>
        [.. score.Tracks.SelectMany(NotesOf).Select(note =>
            $"{note.SlideOutType} {note.SlideTarget is not null} {note.IsHammerPullOrigin} {note.HammerPullDestination is not null} {note.ShowStringNumber} {note.HasEffectSlur} {note.EffectSlurDestination is not null} {note.EffectSlurOrigin is not null} {note.Beat.EffectSlurDestination is not null}")];

    [Fact]
    public void MergeTracks_IntoAPiano_TakesOffTheMarksThatNeedAString_AndUndoBringsThemBack()
    {
        var score = MarkedSong();
        var marks = Marks(score);
        var content = EditTestHelper.SavedContent(score);
        var command = new MergeTracksAsVoicesCommand([0, 1]);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("2 slides, 1 hammer-on and 1 circled string number were taken off, because a track without strings has none.", result.Message);
        var notes = NotesOf(score.Tracks[0]);
        Assert.All(notes, note => Assert.False(note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato));
        Assert.All(notes, note => Assert.False(note.IsHammerPullOrigin || note.ShowStringNumber || note.HasEffectSlur || note.IsEffectSlurOrigin || note.Beat.IsEffectSlurOrigin));
        Assert.All(notes, note => Assert.True(note.EffectSlurDestination is null && note.EffectSlurOrigin is null && note.Beat.EffectSlurDestination is null && note.Beat.EffectSlurOrigin is null));
        var reopened = TestSongs.RoundTrip(score);
        Assert.True(NotesOf(reopened.Tracks[0])[6].HasBend);
        Assert.Equal(SlideOutType.OutDown, NotesOf(reopened.Tracks[0])[7].SlideOutType);
        Assert.Equal(MidiWriter.ToBytes(score), MidiWriter.ToBytes(reopened));

        command.Undo(score);
        Assert.Equal(marks, Marks(score));
        Assert.Equal(content, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void MergeTracks_TheFirstChosenTrackIsKept_WhateverItsNumber_AndTheOtherTracksStay()
    {
        var score = Song(Header + TrackA + TrackB + "\\track \"C\" :4 r r r r | 9.6 9.6 9.6 9.6 |");
        var sounding = Sounding(score);

        var merged = new MergeTracksAsVoicesCommand([2, 0]).Apply(score);

        Assert.True(merged.Success, merged.Message);
        Assert.Equal("B: v1 5,6,7,8 / v1 r,r,r,r || C: v1 r,r,r,r ; v2 5,6,7,8 / v1 9,9,9,9 ; v2 5,6,7,8", Read(score));
        Assert.Equal(sounding, Sounding(score));
    }

    [Fact]
    public void MergeTracks_OnADrawnScreenWithBothTracksShown_DrawsAgainWithoutTheLeftTrack_AndShowsTheKeptTrack()
    {
        using var screen = Open(Song(TwoTracks));
        screen.Draw().Dispose();
        Assert.Equal([0, 1], screen.ShownTracks);

        var merged = screen.Apply(new MergeTracksAsVoicesCommand([0, 1]));

        Assert.True(merged.Success, merged.Message);
        Assert.Equal("", screen.DrawProblem);
        Assert.Equal([0], screen.ShownTracks);
        screen.Draw().Dispose();
        Assert.Equal("", screen.DrawProblem);
    }

    [Fact]
    public void MergeTracks_ASongWithAnEditorScreen_IsOneUndoStep_AndUndoBringsTheTrackBack()
    {
        var screen = Open(Song(TwoTracks));
        string before = Read(screen.Score);

        Assert.True(screen.Apply(new MergeTracksAsVoicesCommand([0, 1])).Success);
        Assert.Equal("Undo Merge tracks as voices", screen.History.UndoText);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);

        Assert.Equal(before, Read(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Single(screen.Score.Tracks);
    }

    [Fact]
    public void MergeTracks_Refuses_WithNothingChanged_WhenTheTracksCannotBeMerged()
    {
        var score = Song(TwoTracks);
        string before = Read(score);
        var fiveTracks = Song(Header + string.Concat(Enumerable.Range(1, 5).Select(number => $"\\track \"T{number}\" :4 5.6 6.6 7.6 8.6 | ")));
        var withDrums = Song(Header + TrackA + "\\track \"D\" \\instrument percussion :4 42 38 42 38 |");
        var emptySecond = Song(Header + TrackA + "\\track \"E\" :4 r r r r | r r r r |");

        Assert.Equal("Choose at least two tracks: the first one keeps the others as voices.", new MergeTracksAsVoicesCommand([0]).Apply(score).Message);
        Assert.Equal("A track is chosen twice.", new MergeTracksAsVoicesCommand([0, 0]).Apply(score).Message);
        Assert.Equal("There is no such track in this song.", new MergeTracksAsVoicesCommand([0, 5]).Apply(score).Message);
        Assert.Equal("The tracks need 5 voices on one staff, but a staff has at most 4.", new MergeTracksAsVoicesCommand([0, 1, 2, 3, 4]).Apply(fiveTracks).Message);
        Assert.Equal("Drum tracks cannot be merged with pitched tracks.", new MergeTracksAsVoicesCommand([0, 1]).Apply(withDrums).Message);
        Assert.Equal("The other tracks have no notes, so nothing was merged.", new MergeTracksAsVoicesCommand([0, 1]).Apply(emptySecond).Message);
        Assert.Equal(before, Read(score));
        Assert.Equal(2, score.Tracks.Count);
    }

    [Fact]
    public void MergeVoices_JoinsNotesThatSoundTogetherIntoChords_EveryNoteSoundsAtTheSameTimeAndPitch_KeptByASave_AndUndoneByUndo()
    {
        var score = Song(TwoTracks);
        Assert.True(new MergeTracksAsVoicesCommand([0, 1]).Apply(score).Success);
        var sounding = Sounding(score);
        var command = new MergeVoicesCommand([Item(0, 0, 0, 0)]);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, command, Read);

        Assert.Equal("A: v1 5+5,6+6,7+7,8+8 ; v2 r,r,r,r / v1 5,6,7,8", applied);
        Assert.True(new MergeVoicesCommand([Item(0, 0, 0, 0)]).Apply(score).Success);
        Assert.Equal(sounding, Sounding(score));
        AssertSavedAndReopened(score);
    }

    [Fact]
    public void MergeVoices_ALongerNoteStays_AndTheMessageNamesTheBarsThatCouldNotBeJoined()
    {
        var score = Song(Header + TrackA + "\\track \"B\" :2 5.5 :4 7.5 8.5 | r r r r |");
        Assert.True(new MergeTracksAsVoicesCommand([0, 1]).Apply(score).Success);
        var sounding = Sounding(score);

        var result = new MergeVoicesCommand([Item(0, 0, 0, 0)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1 beat could not be joined and stays in its voice: bar 1.", result.Message);
        Assert.Equal("A: v1 5,6,7+7,8+8 ; v2 5,r,r / v1 5,6,7,8", Read(score));
        Assert.Equal(sounding, Sounding(score));
    }

    [Fact]
    public void MergeVoices_Refuses_WhenNothingIsSelected_WhenThereIsOnlyOneVoice_AndWhenNothingCanJoin()
    {
        var score = Song(OneTrack);
        var longer = Song(Header + TrackA + "\\track \"B\" :2 5.5 7.5 | r r r r |");
        Assert.True(new MergeTracksAsVoicesCommand([0, 1]).Apply(longer).Success);

        Assert.Equal("Select the bars whose voices are merged.", new MergeVoicesCommand([]).Apply(score).Message);
        Assert.Equal("The selected bars have no voice 2, 3 or 4 with notes, so there is nothing to merge.", new MergeVoicesCommand([Item(0, 0, 0, 0)]).Apply(score).Message);
        var nothing = new MergeVoicesCommand([Item(0, 0, 0, 0)]).Apply(longer);
        Assert.False(nothing.Success);
        Assert.Equal("No note of voice 2, 3 or 4 starts and ends with a beat of voice 1 (without a tie, the same string or a different text or mark): bar 1. Nothing was merged.", nothing.Message);
    }

    [Fact]
    public void SplitVoices_GiveEachVoiceItsOwnTrack_NamedByTheProgram_EveryNoteKept_KeptByASave_AndUndoneByUndo()
    {
        var score = Song(OneTrack);
        Assert.True(new MoveToVoiceCommand([Item(0, 0, 0, 1), Item(0, 0, 0, 2)], 2).Apply(score).Success);
        Assert.True(new MoveToVoiceCommand([Item(0, 1, 0, 3)], 3).Apply(score).Success);
        var sounding = Sounding(score);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new SplitVoicesIntoTracksCommand(0), Read);

        Assert.Equal("G: v1 5,r,r,8 / v1 5,6,7,r || G voice 2: v1 r,6,7,r / v1 r || G voice 3: v1 r / v1 r,8", applied);
        var result = new SplitVoicesIntoTracksCommand(0).Apply(score);
        Assert.Equal("Split into 3 tracks: G, G voice 2, G voice 3.", result.Message);
        Assert.Equal(sounding, Sounding(score));
        AssertSavedAndReopened(score);
    }

    [Fact]
    public void SplitVoices_TheNewTrackSoundsAndIsTunedLikeTheTrack_AndIsOneUndoStep()
    {
        var score = Song(OneTrack);
        Assert.True(new MoveToVoiceCommand([Item(0, 0, 0, 1)], 2).Apply(score).Success);
        Assert.True(new SetTuningCommand(0, DropD, 2, TuningKeep.Frets).Apply(score).Success);
        var screen = Open(score);
        string before = Read(screen.Score);

        Assert.True(screen.Apply(new SplitVoicesIntoTracksCommand(0)).Success);

        var original = screen.Score.Tracks[0];
        var added = screen.Score.Tracks[1];
        Assert.Equal(original.PlaybackInfo.Program, added.PlaybackInfo.Program);
        Assert.Equal(original.Staves[0].Capo, added.Staves[0].Capo);
        Assert.Equal(original.Staves[0].Tuning, added.Staves[0].Tuning);
        Assert.NotEqual(original.PlaybackInfo.PrimaryChannel, added.PlaybackInfo.PrimaryChannel);
        Assert.Equal("Undo Split voices into tracks", screen.History.UndoText);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Read(screen.Score));
    }

    [Fact]
    public void SplitVoices_Refuses_WhenNoVoiceTwoToFourHasNotes()
    {
        var score = Song(OneTrack);

        var result = new SplitVoicesIntoTracksCommand(0).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("The track has no voice 2, 3 or 4 with notes, so there is nothing to split.", result.Message);
        Assert.Single(score.Tracks);
    }

    [Fact]
    public void SplitChord_PutsTheNotesFromThePitchUpInANewTrack_EveryNoteKept_KeptByASave_AndUndoneByUndo()
    {
        var score = Song(Header + "\\track \"K\" :4 (0.6 0.1) (2.6 2.1) 3.6 5.1 | 0.6 (3.6 3.1) 5.6 7.6 |");
        var sounding = Sounding(score);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new SplitChordByPitchCommand(0, 52), Read);

        Assert.Equal("K: v1 0,2,3,r / v1 0,3,5,7 || K high: v1 0,2,r,5 / v1 r,3,r,r", applied);
        var result = new SplitChordByPitchCommand(0, 52).Apply(score);
        Assert.Equal("Notes from E3 up went to the new track K high.", result.Message);
        Assert.Equal(sounding, Sounding(score));
        Assert.All(score.Tracks[1].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes), note => Assert.True(note.RealValue >= 52));
        Assert.All(score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes), note => Assert.True(note.RealValue < 52));
        AssertSavedAndReopened(score);
    }

    [Fact]
    public void SplitChord_Refuses_WhenAllNotesAreOnOneSide_ForADrumTrack_AndForAPitchOutOfRange()
    {
        var score = Song(OneTrack);
        var drums = Song(Header + "\\track \"D\" \\instrument percussion :4 42 38 42 38 |");

        Assert.Equal("Every note is lower than C6, so there is nothing for a second track.", new SplitChordByPitchCommand(0, 84).Apply(score).Message);
        Assert.Equal("Every note is E2 or higher, so there is nothing for a second track.", new SplitChordByPitchCommand(0, 40).Apply(score).Message);
        Assert.Equal("A drum track has no strings, tuning or sound to change.", new SplitChordByPitchCommand(0, 52).Apply(drums).Message);
        Assert.Equal("Choose a split pitch between C-1 and G9.", new SplitChordByPitchCommand(0, 200).Apply(score).Message);
        Assert.Single(score.Tracks);
    }

    private const string ThreeTracks = Header + "\\track \"Lead\" :4 5.6 6.6 7.6 8.6 | \\track \"Rhythm\" :4 3.5 3.5 3.5 3.5 | \\track \"Bass\" :4 5.5 6.5 7.5 8.5 |";

    private static ToolValues MergeValues(string keep, string added) =>
        new(new Dictionary<string, string> { [TrackVoiceTools.KeepKey] = keep, [TrackVoiceTools.AddKey] = added });

    [Fact]
    public void TheMergeWindow_NamesTheTracks_AndOpensOnTheCursorTrackAndTheNext()
    {
        var screen = Open(Song(ThreeTracks));

        var choices = TrackVoiceTools.SongChoices(screen);

        Assert.Equal(["1: Lead", "2: Rhythm", "3: Bass"], choices[TrackVoiceTools.KeepKey]);
        Assert.Equal(choices[TrackVoiceTools.KeepKey], choices[TrackVoiceTools.AddKey]);
        Assert.Equal([(TrackVoiceTools.KeepKey, "1: Lead"), (TrackVoiceTools.AddKey, "2")], TrackVoiceTools.StartWith(screen));
        var tool = EditorTools.Registry.ForId("merge-tracks-as-voices")!;
        Assert.NotNull(tool.SongChoices);
        Assert.Equal(TrackVoiceTools.ForgottenKeys, tool.ForgottenKeys);
    }

    [Fact]
    public void TheMergeWindow_KeepsTheChosenTrack_AndAddsTheTickedOne()
    {
        var screen = Open(Song(ThreeTracks));

        var itself = TrackVoiceTools.MergeTracksRun(screen, MergeValues("3: Bass", "1 3"));
        Assert.Equal("The track that stays cannot be added to itself.", itself.Message);
        var result = TrackVoiceTools.MergeTracksRun(screen, MergeValues("3: Bass", "1"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Rhythm: v1 3,3,3,3 || Bass: v1 5,6,7,8 ; v2 5,6,7,8", Read(screen.Score));
    }

    // ----- Words on a rest of a joined track -----

    private const string WordsOnRests = Header + TrackA + "\\track \"B\" :4 5.5 6.5 7.5 8.5 | r{txt \"Fade out\"} r{ch \"Am\"} r r |";

    private static Score SongWithWordsOnRests()
    {
        var score = Song(WordsOnRests);
        var beats = score.Tracks[1].Staves[0].Bars[1].Voices[0].Beats;
        beats[2].Lyrics = new List<string> { "la" };
        return score;
    }

    /// <summary>Each beat of bar 2 of the first track as "voice:text,chord name,syllables".</summary>
    private static string WordsOfBarTwo(Score score) => string.Join(" ", score.Tracks[0].Staves[0].Bars[1].Voices.SelectMany(voice => voice.Beats.Select(beat =>
        $"{voice.Index + 1}:{beat.Text},{beat.Chord?.Name},{string.Concat(beat.Lyrics ?? [])}")));

    [Fact]
    public void MergeTracks_KeepsTheTextChordNameAndSyllableOfARestBar_KeptByASave_AndUndoneByUndo()
    {
        var score = SongWithWordsOnRests();

        string words = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MergeTracksAsVoicesCommand([0, 1]), WordsOfBarTwo);

        Assert.EndsWith("2:Fade out,, 2:,Am, 2:,,la 2:,,", words, StringComparison.Ordinal);
        EditTestHelper.AssertUndoRestoresBytes(SongWithWordsOnRests(), new MergeTracksAsVoicesCommand([0, 1]));
    }

    [Fact]
    public void MergeTracks_AFirstTrackThatOnlySlapsTheStrings_KeepsItsVoice()
    {
        var score = Song(Header + "\\track \"A\" :4 r r r r | \\track \"B\" :4 5.5 6.5 7.5 8.5 |");
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].DeadSlapped = true;

        Assert.True(new MergeTracksAsVoicesCommand([0, 1]).Apply(score).Success);

        Assert.Equal("A: v1 r,r,r,r ; v2 5,6,7,8", Read(score));
        Assert.True(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].DeadSlapped);
    }

    private const string ChordOnARestIntoAnEmptyPiano = Header + "\\track \"Piano\" \\instrument 0 \\tuning E4 B3 G3 D3 A2 E2 :1 r | r | "
        + "\\track \"A\" :4 5.6 6.6 7.6 8.6 | r{ch \"Am\"} r r r | "
        + "\\track \"B\" :4 5.5 6.5 7.5 8.5 | 5.5 6.5 7.5 8.5 | "
        + "\\track \"C\" :4 5.4 6.4 7.4 8.4 | 5.4 6.4 7.4 8.4 | "
        + "\\track \"D\" :4 5.3 6.3 7.3 8.3 | 5.3 6.3 7.3 8.3 |";

    [Fact]
    public void MergeTracks_IntoAnEmptyTrack_AChordNameOnARestIsVoiceOne_AndTheVolumeStays()
    {
        var score = Song(ChordOnARestIntoAnEmptyPiano);
        score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Automations.Add(new Automation { Type = AutomationType.Volume, Value = 5 });

        Assert.True(new MergeTracksAsVoicesCommand([0, 1, 2, 3, 4]).Apply(score).Success);

        string expected = "Piano: v1 5,6,7,8 ; v2 5,6,7,8 ; v3 5,6,7,8 ; v4 5,6,7,8 / v1 r,r,r,r ; v2 5,6,7,8 ; v3 5,6,7,8 ; v4 5,6,7,8";
        Assert.Equal(expected, Read(score));
        var first = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0];
        Assert.Equal("Am", first.Chord?.Name);
        Assert.Contains(first.Automations, change => change.Type == AutomationType.Volume && change.Value == 5);
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(expected, Read(reopened));
        Assert.Equal("Am", reopened.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Chord?.Name);
    }

    // ----- A first track without music -----

    private const string EmptyFirst = Header + "\\track \"Piano\" \\instrument 0 \\tuning E4 B3 G3 D3 A2 E2 :1 r | r | r | "
        + "\\track \"A\" :4 5.6 6.6 7.6 8.6 | r.1 | :4 5.6 6.6 7.6 8.6 | "
        + "\\track \"B\" :4 5.5 6.5 7.5 8.5 | 5.5 6.5 7.5 8.5 | 5.5 6.5 7.5 8.5 |";

    private static Score EmptyPiano()
    {
        var score = Song(EmptyFirst);
        score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Automations.Add(new Automation { Type = AutomationType.Volume, Value = 5 });
        return score;
    }

    private static bool HasTheVolumeInBarThree(Score score) =>
        score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Automations.Any(change => change.Type == AutomationType.Volume && change.Value == 5);

    [Fact]
    public void AnEmptyFirstTrack_GivesNoVoiceOfItsOwn_AndKeepsItsSoundAndVolume()
    {
        var score = EmptyPiano();

        Assert.True(new MergeTracksAsVoicesCommand([0, 1, 2]).Apply(score).Success);

        Assert.Equal("Piano: v1 5,6,7,8 ; v2 5,6,7,8 / v1 r ; v2 5,6,7,8 / v1 5,6,7,8 ; v2 5,6,7,8", Read(score));
        Assert.Equal(0, (int)score.Tracks[0].PlaybackInfo.Program);
        Assert.True(HasTheVolumeInBarThree(score));
        // A Guitar Pro save leaves out every volume change inside a song (GuitarProSounds says so), so only the sound is read back.
        Assert.Equal(0, (int)TestSongs.RoundTrip(score).Tracks[0].PlaybackInfo.Program);
        EditTestHelper.AssertUndoAndRedo(EmptyPiano(), new MergeTracksAsVoicesCommand([0, 1, 2]));
    }

    [Fact]
    public void AfterMergingIntoAnEmptyTrack_MergeVoicesIntoChords_JoinsEveryBeat()
    {
        var score = EmptyPiano();
        Assert.True(new MergeTracksAsVoicesCommand([0, 1, 2]).Apply(score).Success);
        List<SelectedItem> everyBeat = [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices.SelectMany(voice =>
            voice.Beats.Select(beat => Item(0, (int)bar.Index, (int)voice.Index, (int)beat.Index))))];

        Assert.True(new MergeVoicesCommand(everyBeat).Apply(score).Success);

        var bars = score.Tracks[0].Staves[0].Bars;
        Assert.All(new[] { bars[0], bars[2] }, bar => Assert.All(bar.Voices[0].Beats, beat => Assert.Equal(2, beat.Notes.Count)));
    }

    [Fact]
    public void AnEmptyFirstTrack_TakesFourTracks_ButOneWithAChordNameKeepsItsVoice()
    {
        const string more = " \\track \"C\" :4 5.4 6.4 7.4 8.4 | r.1 | r | \\track \"D\" :4 5.3 6.3 7.3 8.3 | r.1 | r |";

        Assert.True(new MergeTracksAsVoicesCommand([0, 1, 2, 3, 4]).Apply(Song(EmptyFirst + more)).Success);

        var named = Song(EmptyFirst);
        var beat = named.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        beat.ChordId = ChordNaming.IdFor(beat, "Am", []);
        Assert.True(new MergeTracksAsVoicesCommand([0, 1, 2]).Apply(named).Success);
        Assert.StartsWith("Piano: v1 r ; v2 5,6,7,8 ; v3 5,6,7,8", Read(named), StringComparison.Ordinal);
    }

    [Fact]
    public void TheMergeLines_AreInTheVoiceMenu_SplitIntoTracksInTheEditMenu_WithNoKeys_AndTheToolsAreRegistered()
    {
        var voice = EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.VoiceMenuTitle);
        var edit = EditorMenuBar.Menus.Single(menu => menu.Title == "Edit");

        Assert.Contains("Merge voices into chords", voice.Lines.Select(line => line.Label));
        Assert.Contains("Merge tracks as voices…", voice.Lines.Select(line => line.Label));
        Assert.Contains("Split into tracks…", edit.Lines.Select(line => line.Label));
        Assert.DoesNotContain("Merge voices into chords", edit.Lines.Select(line => line.Label));
        Assert.DoesNotContain("Merge tracks as voices…", edit.Lines.Select(line => line.Label));
        Assert.All(new[] { EditorAction.MergeVoices, EditorAction.MergeTracksAsVoices, EditorAction.SplitIntoTracks }, action => Assert.Equal("", EditorKeys.ShortcutOf(action)));
        Assert.NotNull(EditorTools.Registry.ForId("merge-voices"));
        Assert.NotNull(EditorTools.Registry.ForId("merge-tracks-as-voices"));
        Assert.NotNull(EditorTools.Registry.ForId("split-into-tracks"));
    }

    [Theory]
    [InlineData("tuning")]
    [InlineData("capo")]
    [InlineData("source transposes")]
    [InlineData("target transposes")]
    public void MergeTracks_KeepsHarmonicsTiesSlidesAndHammerOns_AndUndoPutsTheFileBack(string difference)
    {
        var score = TrackOperationTests.LinkedNotesSong(difference);
        var expected = TrackOperationTests.Links(score.Tracks[1]);

        var result = new MergeTracksAsVoicesCommand([0, 1]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, TrackOperationTests.Links(Assert.Single(score.Tracks)));
        // A Guitar Pro file does not store the transposition set by hand on the target, so that song is not compared after saving.
        if (difference != "target transposes")
        {
            Assert.Equal(expected, TrackOperationTests.Links(TestSongs.RoundTrip(score).Tracks[0]));
        }

        EditTestHelper.AssertUndoRestoresBytes(TrackOperationTests.LinkedNotesSong(difference), new MergeTracksAsVoicesCommand([0, 1]));
    }

    private const string TwoHands = Header + "\\track \"P\" \\instrument 0 :4 c5 d3 e5 f2 | g4 g4 a2 b4 |";

    /// <summary>A piano track with two staves, split at the pitch.</summary>
    private static Score TwoStaffPiano(int splitPitch)
    {
        var score = Song(TwoHands);
        Assert.True(new SetStavesCommand(0, true, splitPitch).Apply(score).Success);
        return score;
    }

    private static List<int> Pitches(Track track) =>
        [.. track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue)];

    [Fact]
    public void SplitChordByPitch_OnATwoStaffPiano_SortsBothStaves_AndUndoGivesTheOldSong()
    {
        // Split at C5, so the lower staff has notes from C4 up too.
        var score = TwoStaffPiano(72);
        var sounding = Sounding(score);
        EditTestHelper.AssertUndoRestoresBytes(score, new SplitChordByPitchCommand(0, 60));

        var result = new SplitChordByPitchCommand(0, 60).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(Pitches(score.Tracks[0]), pitch => Assert.True(pitch < 60));
        Assert.All(Pitches(score.Tracks[1]), pitch => Assert.True(pitch >= 60));
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void SplitVoices_FindsAVoiceTwoInTheLowerStaff_AndUndoGivesTheOldSong()
    {
        var score = TwoStaffPiano(60);
        Assert.True(new MoveToVoiceCommand([new SelectedItem(new BeatPosition(0, 1, 0, 0, 1), null)], 2).Apply(score).Success);
        var sounding = Sounding(score);
        EditTestHelper.AssertUndoRestoresBytes(score, new SplitVoicesIntoTracksCommand(0));

        var result = new SplitVoicesIntoTracksCommand(0).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["P", "P voice 2"], score.Tracks.Select(track => track.Name));
        Assert.Equal([50], Pitches(score.Tracks[1]));
        Assert.All(score.Tracks[0].Staves[1].Bars, bar => Assert.All(bar.Voices.Skip(1), voice => Assert.True(voice.IsEmpty)));
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
    }

    /// <summary>Each beat of the voice as "length (8 = eighth), one dot for each dot, e for empty space : frets or r".</summary>
    private static string Rhythm(Voice voice) => string.Join(",", voice.Beats.Select(beat =>
        $"{(int)beat.Duration}{new string('.', (int)beat.Dots)}{(beat.IsEmpty ? "e" : "")}:{(beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => note.Fret)))}"));

    private static Voice VoiceOf(Score score, int voice) => score.Tracks[0].Staves[0].Bars[0].Voices[voice];

    /// <summary>Voice 1 holds a whole-bar rest (or whole-bar empty space) over a dotted half note of voice 2.</summary>
    private static Score WholeBarOverDottedHalf(string timeSignature, bool isEmptySpace)
    {
        var score = Song($"\\title \"T\" . \\track \"G\" \\ts {timeSignature} r.1 | r.1 | \\voice :2 5.5{{d}} | r.1 |");
        if (isEmptySpace)
        {
            VoiceOf(score, 0).Beats[0].IsEmpty = true;
            AddVoiceCommand.Finish([score.Tracks[0].Staves[0].Bars[0]]);
        }

        return score;
    }

    [Theory]
    [InlineData("3 4", false)]
    [InlineData("3 4", true)]
    [InlineData("6 8", false)]
    [InlineData("6 8", true)]
    public void MergeVoices_IntoAWholeBarRestOrEmptySpace_TheNoteIsDrawnPlayedAndSaved_AndUndone(string timeSignature, bool isEmptySpace)
    {
        var score = WholeBarOverDottedHalf(timeSignature, isEmptySpace);
        var sounding = Sounding(score);

        var result = new MergeVoicesCommand([Item(0, 0, 0, 0)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("2.:5", Rhythm(VoiceOf(score, 0)));
        Assert.Equal(2880, VoiceOf(score, 0).Beats[0].PlaybackDuration);
        Assert.Equal(sounding, Sounding(score));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal("2.:5", Rhythm(VoiceOf(reopened, 0)));
        Assert.Equal(sounding, Sounding(reopened));
        EditTestHelper.AssertUndoRestoresBytes(WholeBarOverDottedHalf(timeSignature, isEmptySpace), new MergeVoicesCommand([Item(0, 0, 0, 0)]));
    }

    /// <summary>Voice 1 is not used in the bar (a stand-in with a text), the notes are all in voice 2.</summary>
    private static Score UnusedVoiceOne(string voiceTwo)
    {
        var score = Song($"\\title \"T\" . \\track \"G\" r.1 | r.1 | \\voice {voiceTwo} | r.1 |");
        var first = VoiceOf(score, 0);
        first.Beats.Clear();
        first.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Quarter, Text = "Intro" });
        AddVoiceCommand.Finish([score.Tracks[0].Staves[0].Bars[0]]);
        return score;
    }

    [Theory]
    [InlineData(":4 5.5 6.5 7.5 8.5", "4:5,4:6,4:7,4:8")]
    [InlineData(":8 5.5{tu 3} 6.5{tu 3} 7.5{tu 3} :4 8.5 :2 r", "8:5,8:6,8:7,4:8,2:r")]
    public void MergeVoices_IntoAnUnusedVoiceOne_GivesItTheRhythmOfTheNotes_KeptByASave_AndUndone(string voiceTwo, string expected)
    {
        var score = UnusedVoiceOne(voiceTwo);
        var sounding = Sounding(score);

        var result = new MergeVoicesCommand([Item(0, 0, 0, 0)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal(expected, Rhythm(VoiceOf(score, 0)));
        Assert.Equal("Intro", VoiceOf(score, 0).Beats[0].Text);
        Assert.Equal(sounding, Sounding(score));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(expected, Rhythm(VoiceOf(reopened, 0)));
        Assert.Equal(sounding, Sounding(reopened));
        EditTestHelper.AssertUndoRestoresBytes(UnusedVoiceOne(voiceTwo), new MergeVoicesCommand([Item(0, 0, 0, 0)]));
        EditTestHelper.AssertRedoRepeatsApply(UnusedVoiceOne(voiceTwo), new MergeVoicesCommand([Item(0, 0, 0, 0)]));
    }

    private const string TwoVoicesOfHalves = "\\title \"T\" . \\track \"G\" :2 5.6 6.6 | r.1 | \\voice :2 5.5 7.5 | r.1 |";

    private static Score MarkedVoiceTwo()
    {
        var score = Song(TwoVoicesOfHalves);
        score.Tracks[0].Staves[0].AddChord("1", new Chord { Name = "Am", ShowDiagram = false });
        var marked = VoiceOf(score, 1).Beats[0];
        marked.Text = "soft";
        marked.ChordId = "1";
        marked.Lyrics = ["la"];
        marked.TremoloPicking = new TremoloPickingEffect { Marks = 2 };
        marked.Crescendo = CrescendoType.Crescendo;
        return score;
    }

    private static string FiveMarks(Score score)
    {
        var beat = VoiceOf(score, 0).Beats[0];
        return $"{beat.Text}|{beat.Chord?.Name}|{string.Join(" ", beat.Lyrics ?? [])}|{beat.TremoloPicking?.Marks}|{beat.Crescendo}";
    }

    [Fact]
    public void MergeVoices_TakesTextChordNameLyricTremoloAndCrescendoAlong_KeptByASave_AndUndone()
    {
        var score = MarkedVoiceTwo();

        var result = new MergeVoicesCommand([Item(0, 0, 0, 0)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("soft|Am|la|2|Crescendo", FiveMarks(score));
        Assert.Equal("soft|Am|la|2|Crescendo", FiveMarks(TestSongs.RoundTrip(score)));
        EditTestHelper.AssertUndoRestoresBytes(MarkedVoiceTwo(), new MergeVoicesCommand([Item(0, 0, 0, 0)]));
    }

    [Fact]
    public void MergeVoices_TakesEveryOtherTechniqueOfTheBeatAlong_AndASoundChangeStaysAtItsTime()
    {
        var score = Song(TwoVoicesOfHalves);
        var marked = VoiceOf(score, 1).Beats[0];
        marked.Tap = true;
        marked.BrushType = BrushType.BrushUp;
        marked.PickStroke = PickStroke.Down;
        marked.Vibrato = VibratoType.Slight;
        marked.Fade = FadeType.FadeIn;
        marked.Golpe = GolpeType.Finger;
        marked.Rasgueado = Rasgueado.Ii;
        marked.WahPedal = WahPedal.Open;
        marked.BarreShape = BarreShape.Full;
        marked.BarreFret = 2;
        marked.Slashed = true;
        marked.WhammyBarType = WhammyType.Dive;
        marked.WhammyBarPoints = [new BendPoint(0, 0), new BendPoint(60, -4)];
        // Not a tempo: finishing moves that one to the master bar.
        marked.Automations.Add(new Automation { Type = AutomationType.Volume, Value = 10 });

        Assert.True(new MergeVoicesCommand([Item(0, 0, 0, 0)]).Apply(score).Success);

        var joined = VoiceOf(score, 0).Beats[0];
        Assert.True(joined.Tap && joined.Slashed);
        Assert.Equal((BrushType.BrushUp, PickStroke.Down, VibratoType.Slight, FadeType.FadeIn), (joined.BrushType, joined.PickStroke, joined.Vibrato, joined.Fade));
        Assert.Equal((GolpeType.Finger, Rasgueado.Ii, WahPedal.Open, BarreShape.Full), (joined.Golpe, joined.Rasgueado, joined.WahPedal, joined.BarreShape));
        Assert.Equal(2, joined.BarreFret);
        Assert.Equal(2, joined.WhammyBarPoints!.Count);
        Assert.Equal(AutomationType.Volume, Assert.Single(VoiceOf(score, 1).Beats[0].Automations).Type);
    }

    [Fact]
    public void MergeVoices_ABeatWithItsOwnTapping_KeepsIt_AndADifferentTextLeavesTheBeatInItsVoice()
    {
        var score = Song(TwoVoicesOfHalves);
        VoiceOf(score, 0).Beats[0].Tap = true;
        VoiceOf(score, 0).Beats[1].Text = "up";
        VoiceOf(score, 1).Beats[1].Text = "down";

        var result = new MergeVoicesCommand([Item(0, 0, 0, 0)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1 beat could not be joined and stays in its voice: bar 1.", result.Message);
        Assert.True(VoiceOf(score, 0).Beats[0].Tap);
        Assert.Equal("2:5+5,2:6", Rhythm(VoiceOf(score, 0)));
        Assert.Equal("2:r,2:7", Rhythm(VoiceOf(score, 1)));
        Assert.Equal(("up", "down"), (VoiceOf(score, 0).Beats[1].Text, VoiceOf(score, 1).Beats[1].Text));
    }

    [Theory]
    [InlineData("r r r r", (int)DynamicValue.F, (int)DynamicValue.P, "")]
    [InlineData("3.6 r r r", (int)DynamicValue.MF, (int)DynamicValue.MF, "1 note took the loudness of voice 1: bar 1.")]
    public void MergeVoices_ASoftNoteKeepsItsLoudnessOverARest_AndTheMessageSaysWhenItTakesAnother(string voiceOne, int loudnessOne, int expected, string message)
    {
        var score = Song(Header + "\\track \"G\" :4 " + voiceOne + " | r.1 | \\voice :4 5.5 r r r | r.1 |");
        var voices = score.Tracks[0].Staves[0].Bars[0].Voices;
        voices[0].Beats[0].Dynamics = (DynamicValue)loudnessOne;
        voices[1].Beats[0].Dynamics = DynamicValue.P;
        BarRules.Finish([voices[0].Bar]);
        var merge = () => new MergeVoicesCommand([Item(0, 0, 0, 0)]);
        EditTestHelper.AssertUndoRestoresBytes(score, merge());

        var result = merge().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(message, result.Message);
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal((DynamicValue)expected, reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Dynamics);
    }

    private static string DrumLists(Score score) =>
        string.Join(" | ", score.Tracks.Select(track => string.Join(",", track.PercussionArticulations.Select(drum => drum.OutputMidiNumber))));

    [Fact]
    public void MergeTracks_OfTwoDrumKits_UndoTakesTheAddedDrumOutOfTheFirstKitAgain()
    {
        // alphaTex gives each drum track a list of the drums it uses only, so the two kits differ.
        const string song = Header + "\\track \"C\" \\instrument percussion :4 42 38 42 38 | \\track \"D\" \\instrument percussion :4 56 56 56 56 |";
        var score = Song(song);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);
        string listsBefore = DrumLists(score);
        int drumsBefore = score.Tracks[0].PercussionArticulations.Count;

        Assert.True(history.Do(new MergeTracksAsVoicesCommand([0, 1])).Success);

        Assert.Equal(drumsBefore + 1, score.Tracks[0].PercussionArticulations.Count);
        var merged = EditTestHelper.SavedContent(score);
        string mergedList = DrumLists(score);
        Assert.True(history.Undo().Success);
        Assert.Equal(listsBefore, DrumLists(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(mergedList, DrumLists(score));
        Assert.Equal(merged, EditTestHelper.SavedContent(score));
    }

    private static void Pedal(Score score, int track, double down, double up)
    {
        var bar = score.Tracks[track].Staves[0].Bars[0];
        bar.SustainPedals.Add(new SustainPedalMarker { Bar = bar, PedalType = SustainPedalMarkerType.Down, RatioPosition = down });
        bar.SustainPedals.Add(new SustainPedalMarker { Bar = bar, PedalType = SustainPedalMarkerType.Up, RatioPosition = up });
    }

    private static string Pedals(Score score) => string.Join(" ", score.Tracks[0].Staves[0].Bars.SelectMany(bar =>
        bar.SustainPedals.Select(mark => FormattableString.Invariant($"{bar.Index}:{mark.PedalType}@{mark.RatioPosition}"))));

    [Fact]
    public void MergeTracks_TheSecondTracksPedalComesAlong_KeptByASave_AndUndoneByUndo()
    {
        var score = Song(TwoTracks);
        Pedal(score, 1, 0, 0.5);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MergeTracksAsVoicesCommand([0, 1]), Pedals);

        Assert.Equal("0:Down@0 0:Up@0.5", applied);
    }

    [Theory]
    [InlineData(0.25, "The sustain pedal of B was left out, because a staff has only one pedal.")]
    [InlineData(0, "")]
    public void MergeTracks_TheFirstTracksPedalStays_AndAnotherOneIsNamed(double secondDown, string sentence)
    {
        var score = Song(TwoTracks);
        Pedal(score, 0, 0, 0.5);
        Pedal(score, 1, secondDown, 0.5);
        var before = EditTestHelper.SavedContent(score);
        var command = new MergeTracksAsVoicesCommand([0, 1]);

        var result = command.Apply(score);

        Assert.Equal(sentence, result.Message);
        Assert.Equal("0:Down@0 0:Up@0.5", Pedals(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private static string Frets(Score score) => string.Join(" ", score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars)
        .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Select(note => $"{note.String}.{note.Fret}").Order());

    [Theory]
    [InlineData(":4 2.4 r r r |", "1 note shares a string with another voice (bar 1). Check song lists it.")]
    [InlineData(":4 0.4 5.6 r r |", "2 notes are played by both tracks.")]
    [InlineData(":4 r 2.4 r r |", "")]
    public void MergeTracks_NamesNotesThatShareAString_AndKeepsEveryStringAndFret(string second, string sentence)
    {
        var score = Song(Header + "\\track \"A\" :4 0.4 5.6 r r | \\track \"B\" " + second);
        string frets = Frets(score);
        var before = EditTestHelper.SavedContent(score);
        var command = new MergeTracksAsVoicesCommand([0, 1]);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(frets, Frets(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void MergeTracks_NamesAtMostEightBarsOfSharedStrings()
    {
        string first = string.Concat(Enumerable.Repeat(":4 0.4 r r r | ", 9));
        string second = string.Concat(Enumerable.Repeat(":4 2.4 r r r | ", 9));
        var score = Song(Header + "\\track \"A\" " + first + "\\track \"B\" " + second);

        var result = new MergeTracksAsVoicesCommand([0, 1]).Apply(score);

        Assert.Equal("9 notes share a string with another voice (bars 1, 2, 3, 4, 5, 6, 7, 8 …). Check song lists them.", result.Message);
    }

    [Fact]
    public void MergeTracks_KeepsAJoinedBarThatHoldsOnlyADeadSlap()
    {
        var score = Song(Header + "\\track \"A\" :4 5.6 r r r | 5.6 r r r | \\track \"B\" :4 5.5 r r r | r r r r |");
        score.Tracks[1].Staves[0].Bars[1].Voices[0].Beats[0].DeadSlapped = true;

        var result = new MergeTracksAsVoicesCommand([0, 1]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.True(score.Tracks[0].Staves[0].Bars[1].Voices[1].Beats[0].DeadSlapped);
    }
}
