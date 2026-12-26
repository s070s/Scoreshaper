using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class EditorCursorTests
{
    // Track 0: bar 0 has a two-note chord (alphaTex strings 6 and 5, alphaTab strings 1 and 2), a note, a rest, a note; bars 1 and 2 have four notes. Track 1: three bars of four notes.
    private const string TwoTracks =
        "\\track \"A\" :4 (0.6 2.5) 3.4 r 5.3 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | \\track \"B\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 2.6 2.6 2.6 2.6 |";

    private static Score Song() => TestSongs.FromAlphaTex(TwoTracks);

    private static (int Bar, int Beat) Spot(EditorCursor cursor) => (cursor.Bar, cursor.Beat);

    [Fact]
    public void Start_KeepsTheChosenSpotAndStaffKind()
    {
        var cursor = new EditorCursor(Song(), 1, StaffKind.Standard, 2, 3, stringNumber: 4, pitch: 64);

        Assert.Equal((1, StaffKind.Standard, 2, 3, 4, 64), (cursor.Track, cursor.Kind, cursor.Bar, cursor.Beat, cursor.StringNumber, cursor.Pitch));
        cursor.NextBeat();
        cursor.NextBar();
        Assert.Equal(StaffKind.Standard, cursor.Kind);
        cursor.SwitchStaff();
        Assert.Equal(StaffKind.Tab, cursor.Kind);
    }

    [Fact]
    public void BeatMoves_CrossBarsAndStopAtTheEnd()
    {
        var cursor = new EditorCursor(Song(), 0, StaffKind.Tab, 0, 3);

        cursor.NextBeat();
        Assert.Equal((1, 0), Spot(cursor));
        cursor.PreviousBeat();
        Assert.Equal((0, 3), Spot(cursor));
        cursor.PreviousBeat();
        Assert.Equal((0, 2), Spot(cursor));
        Assert.True(cursor.CurrentBeat!.IsRest);
    }

    [Fact]
    public void MovingPastTheLastBeat_GivesTheEndPosition_AndBackComesToTheLastBeat()
    {
        var cursor = new EditorCursor(Song(), 0, StaffKind.Tab, 2, 3);

        cursor.NextBeat();

        Assert.True(cursor.IsAtEnd);
        Assert.Equal(3, cursor.Bar);
        Assert.Null(cursor.Position);
        Assert.Null(cursor.CurrentBeat);
        cursor.NextBeat();
        cursor.NextBar();
        Assert.True(cursor.IsAtEnd);
        cursor.PreviousBeat();
        Assert.False(cursor.IsAtEnd);
        Assert.Equal((2, 3), Spot(cursor));
        cursor.NextBeat();
        cursor.PreviousBar();
        Assert.Equal((2, 0), Spot(cursor));
    }

    [Fact]
    public void BarMoves_GoToTheStartOfTheBar_AndStayAtTheSongEnds()
    {
        var cursor = new EditorCursor(Song(), 0, StaffKind.Tab, 1, 2);

        cursor.NextBar();
        Assert.Equal((2, 0), Spot(cursor));
        cursor.NextBar();
        Assert.Equal((2, 0), Spot(cursor));
        cursor.PreviousBar();
        cursor.PreviousBar();
        cursor.PreviousBar();
        Assert.Equal((0, 0), Spot(cursor));
    }

    [Fact]
    public void LineMoves_UseTheGivenLineList()
    {
        int[] lines = [0, 2];
        var cursor = new EditorCursor(Song(), 0, StaffKind.Tab, 0, 2);

        cursor.NextLine(lines);
        Assert.Equal((2, 0), Spot(cursor));
        cursor.NextLine(lines);
        Assert.Equal((2, 0), Spot(cursor));
        cursor.PreviousLine(lines);
        Assert.Equal((0, 0), Spot(cursor));
        cursor.PreviousLine(lines);
        Assert.Equal((0, 0), Spot(cursor));
    }

    [Fact]
    public void FirstAndLastItem_GoToTheSongEnds()
    {
        var cursor = new EditorCursor(Song(), 0, StaffKind.Tab, 1, 1);

        cursor.LastItem();
        Assert.Equal((2, 3), Spot(cursor));
        Assert.False(cursor.IsAtEnd);
        cursor.FirstItem();
        Assert.Equal((0, 0), Spot(cursor));
    }

    [Fact]
    public void TrackMoves_StayInsideTheSong_AndKeepTheSpot()
    {
        var cursor = new EditorCursor(Song(), 0, StaffKind.Standard, 1, 2);

        cursor.PreviousTrack();
        Assert.Equal(0, cursor.Track);
        cursor.NextTrack();
        cursor.NextTrack();
        Assert.Equal((1, 1, 2), (cursor.Track, cursor.Bar, cursor.Beat));
        Assert.Equal(StaffKind.Standard, cursor.Kind);
    }

    [Fact]
    public void StringMoves_StayOnTheStrings()
    {
        var cursor = new EditorCursor(Song(), 0, StaffKind.Tab, 0, 0);

        cursor.StringDown();
        Assert.Equal(1, cursor.StringNumber);
        for (int step = 0; step < 10; step++)
        {
            cursor.StringUp();
        }

        Assert.Equal(6, cursor.StringNumber);
    }

    [Fact]
    public void PitchMoves_StepInTheKey_ByOctave_AndStopAtTheMidiLimits()
    {
        var cursor = new EditorCursor(Song(), 0, StaffKind.Standard, 0, 0, pitch: 60);

        cursor.PitchStep(1);
        Assert.Equal(62, cursor.Pitch);
        cursor.PitchStep(-1);
        cursor.PitchOctave(1);
        Assert.Equal(72, cursor.Pitch);
        for (int step = 0; step < 12; step++)
        {
            cursor.PitchOctave(1);
        }

        Assert.Equal(120, cursor.Pitch);
        cursor.PitchOctave(1);
        Assert.Equal(120, cursor.Pitch);
    }

    [Fact]
    public void PitchStep_FollowsTheKeySignature_OneLineOrSpaceAtATime()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" \\ks G . :4 1.6 1.6 1.6 1.6 |");
        var cursor = new EditorCursor(score, 0, StaffKind.Standard, 0, 0, pitch: 65);

        cursor.PitchStep(1);
        Assert.Equal(66, cursor.Pitch);
        cursor.PitchStep(1);
        Assert.Equal(67, cursor.Pitch);
        cursor.PitchStep(-1);
        cursor.PitchStep(-1);
        cursor.PitchStep(-1);
        Assert.Equal(62, cursor.Pitch);
    }

    [Fact]
    public void MatchingNote_IsTheNoteOnTheOtherStaff_ByStringOrByPitch()
    {
        var score = Song();
        var onTab = new EditorCursor(score, 0, StaffKind.Tab, 0, 0, stringNumber: 2);
        var onStaff = new EditorCursor(score, 0, StaffKind.Standard, 0, 0, pitch: 40);

        Assert.Equal(2, onTab.MatchingNote!.Fret);
        Assert.Equal(1, onStaff.MatchingNote!.String);
        onTab.StringUp();
        Assert.Null(onTab.MatchingNote);
    }

    [Fact]
    public void Refresh_AfterDeletingBars_MovesToTheNearestSpotThatExists()
    {
        var score = Song();
        var history = new EditHistory(score);
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 2, 3);

        Assert.True(history.Do(new DeleteBarsCommand(1, 2)).Success);
        cursor.Refresh();
        Assert.Equal((0, 3), Spot(cursor));

        history.Undo();
        cursor.Refresh();
        Assert.Equal((0, 3), Spot(cursor));
        Assert.Equal(3, score.Tracks[0].Staves[0].Bars.Count);
    }

    [Fact]
    public void Refresh_AtTheEnd_StaysAtTheEndThroughBarChanges()
    {
        var score = Song();
        var history = new EditHistory(score);
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 3, 0);

        Assert.True(history.Do(new DeleteBarsCommand(2, 2)).Success);
        cursor.Refresh();
        Assert.True(cursor.IsAtEnd);
        Assert.Equal(2, cursor.Bar);

        history.Undo();
        cursor.Refresh();
        Assert.True(cursor.IsAtEnd);
        Assert.Equal(3, cursor.Bar);
    }

    [Fact]
    public void Refresh_AfterDeletingTheTrack_MovesToTheLastTrack()
    {
        var score = Song();
        var history = new EditHistory(score);
        var cursor = new EditorCursor(score, 1, StaffKind.Tab, 1, 1);

        Assert.True(history.Do(new DeleteTrackCommand(1)).Success);
        cursor.Refresh();
        Assert.Equal((0, 1, 1), (cursor.Track, cursor.Bar, cursor.Beat));

        history.Undo();
        cursor.Refresh();
        Assert.NotNull(cursor.CurrentBeat);
    }

    [Fact]
    public void Refresh_AfterAShorterBeatList_MovesToTheLastBeatOfTheBar()
    {
        var score = Song();
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 1, 3);
        var voice = score.Tracks[0].Staves[0].Bars[1].Voices[0];

        voice.Beats.RemoveAt(3);
        cursor.Refresh();

        Assert.Equal((1, 2), Spot(cursor));
    }

    /// <summary>The spoken sentence for a spot of a one-track song; the bar, beat and string are 0-based as the cursor has them (string 1 = the lowest).</summary>
    private static string Spoken(string alphaTex, int bar, int beat, int stringNumber = 1, StaffKind kind = StaffKind.Tab)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        return SpokenCursor.Sentence(score, new EditorCursor(score, 0, kind, bar, beat, stringNumber));
    }

    [Fact]
    public void Spoken_OfANote_SaysBarBeatStringFretLengthAndNoteName()
    {
        // Bar 3, beat 2: the A string (Guitar Pro string 5), fret 4 = C sharp. The cursor's string 2 counted from the bottom is Guitar Pro's string 5.
        const string Song = "\\track \"A\" :4 r r r r | r r r r | r 4.5 r r |";

        Assert.Equal("Bar 3, beat 2, string 5, fret 4, quarter note, C sharp", Spoken(Song, 2, 1, stringNumber: 2));
        Assert.Equal("Bar 3, beat 2, string 4, fret 6, quarter note, G sharp", Spoken("\\track \"A\" :4 r r r r | r r r r | r 6.4 r r |", 2, 1, stringNumber: 3));
    }

    [Fact]
    public void Spoken_OfARest_SaysItsLength_AndOfTheEnd_SaysEndOfSong()
    {
        var score = Song();
        var atRest = new EditorCursor(score, 0, StaffKind.Tab, 0, 2);
        var atEnd = new EditorCursor(score, 0, StaffKind.Tab, 2, 3);
        atEnd.NextBeat();

        Assert.Equal("Bar 1, beat 3, string 6, quarter rest", SpokenCursor.Sentence(score, atRest));
        Assert.Equal("End of song", SpokenCursor.Sentence(score, atEnd));
    }

    [Fact]
    public void Spoken_OfEmptySpace_SaysEmptySpaceWithItsLength_NotRest()
    {
        // Delete on a rest leaves empty space: a beat without a rest sign, which must not be read out as a rest.
        var score = Song();
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].IsEmpty = true;

        Assert.Equal("Bar 1, beat 3, string 6, quarter of empty space", SpokenCursor.Sentence(score, new EditorCursor(score, 0, StaffKind.Tab, 0, 2)));
    }

    [Fact]
    public void Spoken_OnAChord_FollowsTheStringOfTheCursor_AndSaysSoWhenThatStringHasNoNote()
    {
        var score = Song();

        Assert.Equal("Bar 1, beat 1, string 6, fret 0, quarter note, E, chord of 2", SpokenCursor.Sentence(score, new EditorCursor(score, 0, StaffKind.Tab, 0, 0, stringNumber: 1)));
        Assert.Equal("Bar 1, beat 1, string 5, fret 2, quarter note, B, chord of 2", SpokenCursor.Sentence(score, new EditorCursor(score, 0, StaffKind.Tab, 0, 0, stringNumber: 2)));
        Assert.Equal("Bar 1, beat 1, string 4, no note here, quarter note, chord of 2", SpokenCursor.Sentence(score, new EditorCursor(score, 0, StaffKind.Tab, 0, 0, stringNumber: 3)));
    }

    [Fact]
    public void Spoken_SaysDottedAndTripletLengths_AndSpellsAFlatKeyWithFlats()
    {
        Assert.Equal("Bar 1, beat 1, 1 of 2, string 3, fret 3, dotted eighth note, B flat", Spoken("\\ks F :8 3.3 {d} 3.3 |", 0, 0, stringNumber: 4));
        Assert.Equal("Bar 1, beat 1, 1 of 3, string 3, fret 3, triplet eighth note, A sharp", Spoken(":8 3.3 {tu 3} 3.3 {tu 3} 3.3 {tu 3} |", 0, 0, stringNumber: 4));
    }

    [Fact]
    public void Status_CarriesTheSpokenSentence_ThatTheViewAnnounces()
    {
        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);

        Assert.Equal("Bar 1, beat 1, string 6, fret 0, quarter note, E, chord of 2", toolbar.Status().Spoken);
        screen.Cursor.NextBeat();
        Assert.Equal("Bar 1, beat 2, string 6, no note here, quarter note", toolbar.Status().Spoken);
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.Equal("End of song", toolbar.Status().Spoken);
    }

    private static string SentenceAt(Score score, int beat, int stringNumber = 1, StaffKind kind = StaffKind.Tab, int voice = 1, int pitch = 60)
    {
        var cursor = new EditorCursor(score, 0, kind, 0, beat, stringNumber, pitch);
        cursor.SetVoice(voice);
        return SpokenCursor.Sentence(score, cursor);
    }

    [Fact]
    public void Spoken_OnARestOfAStaff_NamesThePitchWithItsOctave_AndNoString()
    {
        var score = TestSongs.FromAlphaTex(":4 r r r r |");

        Assert.Equal("Bar 1, beat 1, C 4, quarter rest", SentenceAt(score, 0, kind: StaffKind.Standard, pitch: 60));
        Assert.Equal("Bar 1, beat 1, D 4, quarter rest", SentenceAt(score, 0, kind: StaffKind.Standard, pitch: 62));
    }

    [Fact]
    public void Spoken_OnASharpOfAPianoStaff_SaysTheNameInWordsWithItsOctave()
    {
        var score = TestSongs.FromAlphaTex("\\tuning piano :4 c#4 r r r |");

        Assert.Equal("Bar 1, beat 1, C sharp 4, quarter note", SentenceAt(score, 0, kind: StaffKind.Standard, pitch: 61));
    }

    [Fact]
    public void Spoken_OnADrumTrack_NamesTheDrum_OnARestAndOnAHit()
    {
        var score = TestSongs.FromAlphaTex("\\track \"D\" \\instrument percussion :4 38 36 r r |");
        var staff = score.Tracks[0].Staves[0];

        string hit = SentenceAt(score, 0, kind: StaffKind.Standard, pitch: 38);
        string restOnSnare = SentenceAt(score, 2, kind: StaffKind.Standard, pitch: 38);
        string restOnKick = SentenceAt(score, 2, kind: StaffKind.Standard, pitch: 36);

        Assert.Contains(DrumKit.NameOf(staff, 38), hit);
        Assert.NotEqual(restOnSnare, restOnKick);
        Assert.Contains(DrumKit.NameOf(staff, 36), restOnKick);
    }

    [Theory]
    [InlineData(":16 5.6 5.6 5.6 5.6 5.6 5.6 5.6 5.6 5.6 5.6 5.6 5.6 5.6 5.6 5.6 5.6 |")]
    [InlineData(":8 5.6 {tu 3} 5.6 {tu 3} 5.6 {tu 3} 5.6 {tu 3} 5.6 {tu 3} 5.6 {tu 3} 5.6 {tu 3} 5.6 {tu 3} 5.6 {tu 3} 5.6 {tu 3} 5.6 {tu 3} 5.6 {tu 3} |")]
    [InlineData(":4 5.6 :8 5.6 {gr} :4 5.6 5.6 {gr} 5.6 5.6 5.6 |")]
    public void Spoken_OfNeighbouringEqualNotes_DiffersFromBeatToBeat(string alphaTex)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        int beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count;

        var sentences = Enumerable.Range(0, beats).Select(beat => SentenceAt(score, beat)).ToList();

        Assert.All(Enumerable.Range(1, beats - 1), beat => Assert.NotEqual(sentences[beat - 1], sentences[beat]));
    }

    [Fact]
    public void Spoken_SaysHeldForATiedNote_AndDeadNoteInPlaceOfTheName()
    {
        var score = TestSongs.FromAlphaTex(":4 5.6 -.6 x.6 r |");

        Assert.Equal("Bar 1, beat 2, string 6, fret 5, held quarter note, A", SentenceAt(score, 1));
        Assert.Equal("Bar 1, beat 3, string 6, fret 0, quarter note, dead note", SentenceAt(score, 2));
    }

    [Fact]
    public void Spoken_NamesTheVoice_WhenItIsNotVoiceOneOrTheBarHasMore()
    {
        var score = TestSongs.FromAlphaTex("\\track \"A\" :4 5.6 r r r | 5.6 r r r | \\voice :4 3.5 r r r | r.1 |");
        var onlyOneVoice = Song();
        var atEnd = new EditorCursor(score, 0, StaffKind.Tab, 2, 0);
        atEnd.SetVoice(2);

        Assert.Equal("Bar 1, beat 1, voice 2, string 6, no note here, quarter note", SentenceAt(score, 0, voice: 2));
        Assert.Equal("Bar 1, beat 1, voice 1, string 6, fret 5, quarter note, A", SentenceAt(score, 0));
        Assert.Contains("voice 2, not in this bar yet", SentenceAt(onlyOneVoice, 0, voice: 2));
        Assert.Equal("End of song, voice 2", SpokenCursor.Sentence(score, atEnd));
    }

    [Fact]
    public void Status_SaysThePlaceFirst_WhenOnlyTheStringChanged_AndTheSameWhenNothingMoved()
    {
        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);
        toolbar.Status();

        screen.Cursor.StringUp();

        const string Expected = "string 5, fret 2, quarter note, B, chord of 2, bar 1, beat 1";
        Assert.Equal(Expected, toolbar.Status().Spoken);
        Assert.Equal(Expected, toolbar.Status().Spoken);
    }

    [Fact]
    public void Status_SaysOnlyTheNewTrackWhileTheSongPlays_AndAtThePauseTheTrackAndThePlace()
    {
        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);
        toolbar.Status();

        screen.Cursor.NextTrack();
        string whilePlaying = toolbar.Status(isPlaying: true).Spoken;
        string paused = toolbar.Status().Spoken;

        Assert.Equal("Track 2, B", whilePlaying);
        Assert.StartsWith("Track 2, B, Bar 1, beat 1, ", paused);
        Assert.Equal(paused, toolbar.Status().Spoken);
    }

    // A kick with a high-mid tom (48, not one of the 18 pieces), then a snare, a hat and a snare.
    private const string DrumsWithATom = "\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 (36 48) 38 42 38 |";
    private const int Kick = 36;
    private const int HighMidTom = 48;

    [Fact]
    public void ADrumOutsideThePieces_IsReachedOnItsBeat_AndNowhereElse()
    {
        var score = TestSongs.FromAlphaTex(DrumsWithATom);
        var cursor = new EditorCursor(score, 0, StaffKind.Standard, 0, 0);
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

        cursor.MoveTo(beat, StaffKind.Standard, null, HighMidTom);

        Assert.Equal(HighMidTom, cursor.Pitch);
        Assert.Equal(HighMidTom, EditorCursor.SoundOf(cursor.MatchingNote!));
        cursor.NextBeat();
        Assert.Equal(Kick, cursor.Pitch);
    }

    [Fact]
    public void UpAndDown_AlsoStopAtTheOtherDrumsOfTheBeat()
    {
        var score = TestSongs.FromAlphaTex(DrumsWithATom);
        var cursor = new EditorCursor(score, 0, StaffKind.Standard, 0, 0, pitch: Kick);

        for (int step = 0; step < 4; step++)
        {
            cursor.DrumStep(1);
        }

        Assert.Equal(HighMidTom, cursor.Pitch);
        cursor.DrumStep(-1);
        Assert.NotEqual(HighMidTom, cursor.Pitch);
        cursor.DrumStep(1);
        Assert.Equal(HighMidTom, cursor.Pitch);
    }

    [Fact]
    public void ACursorFromAGuitarTrack_StandsOnAPieceOfTheKit()
    {
        var score = TestSongs.FromAlphaTex("\\title \"D\" . \\track \"G\" :4 0.6 r r r | \\track \"Drums\" \\instrument percussion :4 36 38 42 38 |");
        var cursor = new EditorCursor(score, 0, StaffKind.Standard, 0, 0, pitch: 60);

        cursor.NextTrack();

        Assert.Equal(Kick, cursor.Pitch);
    }

    private static EditorScreen ScreenWithTheCursorAtTheEnd()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 r r r | \\section \"A\" \"Verse\" 1.6 r r r |");
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(900, 500, 1);
        screen.Cursor.GoToBar(1);
        for (int beat = 0; beat < 4; beat++)
        {
            screen.Cursor.NextBeat();
        }

        Assert.True(screen.Cursor.IsAtEnd);
        return screen;
    }

    [Fact]
    public void AtTheEnd_EveryToolOpensOnABarOfTheSong()
    {
        using var screen = ScreenWithTheCursorAtTheEnd();
        string[] barKeys = ["bar", "firstBar", "lastBar", "fromBar"];
        var failures = new List<string>();

        foreach (var tool in EditorTools.Registry.All.Where(tool => tool.StartWith is not null))
        {
            try
            {
                var wrong = tool.StartWith!(screen).Where(pair => barKeys.Contains(pair.Key) && int.TryParse(pair.Text, out int bar) && (bar < 1 || bar > 2));
                failures.AddRange(wrong.Select(pair => $"{tool.Id}: {pair.Key} is {pair.Text}"));
            }
            catch (ArgumentOutOfRangeException problem)
            {
                failures.Add($"{tool.Id}: {problem.Message}");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void AtTheEnd_DuplicateSectionAndSoundChangeWorkOnTheLastBar()
    {
        using var screen = ScreenWithTheCursorAtTheEnd();
        var soundValues = ToolValues.Defaults(TrackTools.SoundChangeFields);

        Assert.NotEqual("", TrackTools.SoundChangePreview(screen, soundValues));
        var sound = TrackTools.RunSoundChange(screen, soundValues);
        Assert.True(sound.Success, sound.Message);
        var duplicated = SectionDuplicateTool.DuplicateRun(screen, soundValues);

        Assert.True(duplicated.Success, duplicated.Message);
        Assert.Equal(3, screen.Score.MasterBars.Count);
    }

    [Fact]
    public void Spoken_OfABarATrackDoesNotPlay_SaysEmptyBar()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 r r r r |");
        NoteEntryTests.MakeUnused(score, 0, Duration.Sixteenth);

        Assert.Equal("Bar 1, beat 1, string 6, empty bar", SpokenCursor.Sentence(score, new EditorCursor(score, 0, StaffKind.Tab, 0, 0)));
    }

    [Fact]
    public void Position_AfterTheCursorsTrackLeftTheSong_IsInATrackOfTheSong()
    {
        var score = Song();
        var cursor = new EditorCursor(score, 1, StaffKind.Tab, 0, 0);
        new DeleteTrackCommand(1).Apply(score);

        Assert.Equal(0, cursor.Position!.Track);
    }

    private static string StaffSentence(Score score, int beat, int pitch) => SentenceAt(score, beat, kind: StaffKind.Standard, pitch: pitch);

    [Fact]
    public void Spoken_OnAStaffWithoutStrings_NamesTheNotesOfTheBeat_LowestFirst()
    {
        var melody = TestSongs.FromAlphaTex("\\track \"P\" \\instrument 0 :4 c4 d4 a4 r |");
        var chord = TestSongs.FromAlphaTex("\\track \"P\" \\instrument 0 :4 (g4 c4 e4) r r r |");

        Assert.Equal("Bar 1, beat 2, C 4, no note here, the beat has D 4, quarter note", StaffSentence(melody, 1, 60));
        Assert.Equal("Bar 1, beat 3, C 4, no note here, the beat has A 4, quarter note", StaffSentence(melody, 2, 60));
        Assert.Equal("Bar 1, beat 1, D 4, no note here, the beat has C 4, E 4, G 4, quarter note", StaffSentence(chord, 0, 62));
    }

    [Fact]
    public void Spoken_OnADrumTrack_NamesTheDrumsOfTheBeat()
    {
        var score = TestSongs.FromAlphaTex(DrumsWithATom);
        var staff = score.Tracks[0].Staves[0];

        string sentence = StaffSentence(score, 0, 42);

        Assert.Contains($"no note here, the beat has {DrumKit.NameOf(staff, Kick)}, {DrumKit.NameOf(staff, HighMidTom)}, quarter note", sentence);
        Assert.DoesNotContain("chord of", sentence);
    }

    [Fact]
    public void UpAndDown_AlsoStopAtANoteOfTheBeatThatIsNotInTheKey_AndAnEmptyBeatStepsInTheKey()
    {
        var score = TestSongs.FromAlphaTex("\\track \"P\" \\instrument 0 :4 f#4 r r r |");
        var cursor = new EditorCursor(score, 0, StaffKind.Standard, 0, 0, pitch: 65);

        cursor.PitchStep(1);
        Assert.Equal(66, cursor.Pitch);
        Assert.NotNull(cursor.MatchingNote);
        cursor.PitchStep(1);
        Assert.Equal(67, cursor.Pitch);
        cursor.PitchStep(-1);
        Assert.Equal(66, cursor.Pitch);

        cursor.NextBeat();
        cursor.PitchStep(-1);
        Assert.Equal(65, cursor.Pitch);
        cursor.PitchStep(1);
        Assert.Equal(67, cursor.Pitch);
    }

}
