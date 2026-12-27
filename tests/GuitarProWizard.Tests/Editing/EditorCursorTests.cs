using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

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

    // The bass under a guitar of quarter notes: eighths, a triplet of quarter notes and two quarters, a whole note, one rest, a grace note before beat 2.
    private const string Moments =
        "\\track \"G\" :4 1.6 2.6 3.6 4.6 | :4 1.6 2.6 3.6 4.6 | :4 1.6 2.6 3.6 4.6 | :4 1.6 2.6 3.6 4.6 | :4 1.6 2.6 3.6 4.6 | "
        + "\\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :8 1.4 2.4 3.4 4.4 5.4 6.4 7.4 8.4 | :4 1.4{tu 3} 2.4{tu 3} 3.4{tu 3} 4.4 5.4 | "
        + ":1 1.4 | :1 r | :4 1.4 2.4{gr} 3.4 4.4 5.4 |";

    private static EditorCursor OnGuitar(int bar, int beat) => new(TestSongs.FromAlphaTex(Moments), 0, StaffKind.Tab, bar, beat);

    [Theory]
    // Quarters to eighths, to a triplet (the note that sounds), to a whole note, to a bar with one rest, past a grace note.
    [InlineData(0, 2, 4)]
    [InlineData(0, 3, 6)]
    [InlineData(1, 1, 1)]
    [InlineData(1, 2, 3)]
    [InlineData(2, 2, 0)]
    [InlineData(3, 3, 0)]
    [InlineData(4, 1, 2)]
    public void TrackMoves_GoToTheBeatThatSoundsAtTheSameMoment_AndBackToTheSameBeat(int bar, int beat, int expected)
    {
        var cursor = OnGuitar(bar, beat);

        cursor.NextTrack();
        Assert.Equal((bar, expected), Spot(cursor));
        cursor.PreviousTrack();
        Assert.Equal((bar, beat), Spot(cursor));
    }

    [Fact]
    public void TrackMoves_FromAGraceNote_GoToTheMomentOfItsBeat_AndBackToTheGraceNote()
    {
        var cursor = new EditorCursor(TestSongs.FromAlphaTex(Moments), 1, StaffKind.Tab, 4, 1);

        cursor.PreviousTrack();
        Assert.Equal((4, 1), Spot(cursor));
        cursor.NextTrack();
        Assert.Equal((4, 1), Spot(cursor));
    }

    [Fact]
    public void TrackMoves_AfterAnotherMove_UseTheNewPlace()
    {
        var cursor = OnGuitar(2, 2);
        cursor.NextTrack();
        cursor.NextBeat();
        cursor.PreviousBeat();

        cursor.PreviousTrack();

        Assert.Equal((2, 0), Spot(cursor));
    }

    [Fact]
    public void TrackMoves_AtTheEndOfTheSong_StayThere()
    {
        var cursor = OnGuitar(5, 0);

        cursor.NextTrack();

        Assert.True(cursor.IsAtEnd);
    }

    [Fact]
    public void VoiceMoves_GoToTheBeatThatSoundsAtTheSameMoment_AndBack()
    {
        var score = TestSongs.FromAlphaTex("\\voice :8 3.6 4.6 5.6 6.6 7.6 8.6 9.6 10.6 | \\voice :4 3.5 4.5 5.5 6.5 |");
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 0, 5);

        cursor.SetVoice(2);
        Assert.Equal((0, 2), Spot(cursor));
        cursor.SetVoice(1);

        Assert.Equal((0, 5), Spot(cursor));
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

    private const string PlainNote = "Bar 1, beat 1, string 6, fret 3, quarter note, G";

    /// <summary>The sentence for the first note of a one-bar song after <paramref name="mark"/> has put something on it.</summary>
    private static string SpokenWith(Action<Beat, Note> mark, int program = 25)
    {
        var score = TestSongs.FromAlphaTex("\\track \"A\" :4 3.6 r r r |");
        score.Tracks[0].PlaybackInfo.Program = program;
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        mark(beat, beat.Notes[0]);
        return SpokenCursor.Sentence(score, new EditorCursor(score, 0, StaffKind.Tab, 0, 0, 1));
    }

    public static TheoryData<string, Action<Beat, Note>> Marks => new()
    {
        { "palm mute", (_, note) => note.IsPalmMute = true },
        { "let ring", (_, note) => note.IsLetRing = true },
        { "ghost note", (_, note) => note.IsGhost = true },
        { "hammer-on or pull-off", (_, note) => note.IsHammerPullOrigin = true },
        { "slide in from below", (_, note) => note.SlideInType = SlideInType.IntoFromBelow },
        { "slide in from above", (_, note) => note.SlideInType = SlideInType.IntoFromAbove },
        { "shift slide", (_, note) => note.SlideOutType = SlideOutType.Shift },
        { "legato slide", (_, note) => note.SlideOutType = SlideOutType.Legato },
        { "slide out up", (_, note) => note.SlideOutType = SlideOutType.OutUp },
        { "slide out down", (_, note) => note.SlideOutType = SlideOutType.OutDown },
        { "pick slide up", (_, note) => note.SlideOutType = SlideOutType.PickSlideUp },
        { "pick slide down", (_, note) => note.SlideOutType = SlideOutType.PickSlideDown },
        { "bend", (_, note) => note.BendType = BendType.Bend },
        { "vibrato", (_, note) => note.Vibrato = VibratoType.Slight },
        { "vibrato", (beat, _) => beat.Vibrato = VibratoType.Wide },
        { "natural harmonic", (_, note) => note.HarmonicType = HarmonicType.Natural },
        { "artificial harmonic", (_, note) => note.HarmonicType = HarmonicType.Artificial },
        { "pinch harmonic", (_, note) => note.HarmonicType = HarmonicType.Pinch },
        { "tapped harmonic", (_, note) => note.HarmonicType = HarmonicType.Tap },
        { "semi harmonic", (_, note) => note.HarmonicType = HarmonicType.Semi },
        { "feedback harmonic", (_, note) => note.HarmonicType = HarmonicType.Feedback },
        { "trill", (_, note) => note.TrillValue = 70 },
        { "left-hand tap", (_, note) => note.IsLeftHandTapped = true },
        { "turn", (_, note) => note.Ornament = NoteOrnament.Turn },
        { "inverted turn", (_, note) => note.Ornament = NoteOrnament.InvertedTurn },
        { "upper mordent", (_, note) => note.Ornament = NoteOrnament.UpperMordent },
        { "lower mordent", (_, note) => note.Ornament = NoteOrnament.LowerMordent },
        { "whammy bar", (beat, _) => beat.WhammyBarType = WhammyType.Dive },
        { "tremolo picking", (beat, _) => beat.TremoloPicking = new TremoloPickingEffect() },
        { "tapping", (beat, _) => beat.Tap = true },
        { "slap", (beat, _) => beat.Slap = true },
        { "pop", (beat, _) => beat.Pop = true },
        { "dead slap", (beat, _) => beat.DeadSlapped = true },
        { "pick stroke up", (beat, _) => beat.PickStroke = PickStroke.Up },
        { "pick stroke down", (beat, _) => beat.PickStroke = PickStroke.Down },
        { "brush up", (beat, _) => beat.BrushType = BrushType.BrushUp },
        { "brush down", (beat, _) => beat.BrushType = BrushType.BrushDown },
        { "arpeggio up", (beat, _) => beat.BrushType = BrushType.ArpeggioUp },
        { "arpeggio down", (beat, _) => beat.BrushType = BrushType.ArpeggioDown },
        { "fade in", (beat, _) => beat.Fade = FadeType.FadeIn },
        { "fade out", (beat, _) => beat.Fade = FadeType.FadeOut },
        { "volume swell", (beat, _) => beat.Fade = FadeType.VolumeSwell },
        { "accent", (_, note) => note.Accentuated = AccentuationType.Normal },
        { "heavy accent", (_, note) => note.Accentuated = AccentuationType.Heavy },
        { "tenuto", (_, note) => note.Accentuated = AccentuationType.Tenuto },
        { "staccato", (_, note) => note.IsStaccato = true },
        { "8va", (beat, _) => beat.Ottava = Ottavia._8va },
        { "8vb", (beat, _) => beat.Ottava = Ottavia._8vb },
        { "15ma", (beat, _) => beat.Ottava = Ottavia._15ma },
        { "15mb", (beat, _) => beat.Ottava = Ottavia._15mb },
        { "crescendo", (beat, _) => beat.Crescendo = CrescendoType.Crescendo },
        { "diminuendo", (beat, _) => beat.Crescendo = CrescendoType.Decrescendo },
        { "wah open", (beat, _) => beat.WahPedal = WahPedal.Open },
        { "wah closed", (beat, _) => beat.WahPedal = WahPedal.Closed },
        { "golpe", (beat, _) => beat.Golpe = GolpeType.Finger },
        { "rasgueado", (beat, _) => beat.Rasgueado = Rasgueado.Ii },
        { "fermata", (beat, _) => beat.Fermata = new Fermata() },
        { "right hand p", (_, note) => note.RightHandFinger = Fingers.Thumb },
        { "right hand i", (_, note) => note.RightHandFinger = Fingers.IndexFinger },
        { "right hand m", (_, note) => note.RightHandFinger = Fingers.MiddleFinger },
        { "right hand a", (_, note) => note.RightHandFinger = Fingers.AnnularFinger },
        { "right hand c", (_, note) => note.RightHandFinger = Fingers.LittleFinger },
        { "finger 1, right hand p", (_, note) => (note.LeftHandFinger, note.RightHandFinger) = (Fingers.IndexFinger, Fingers.Thumb) },
        { "thumb", (_, note) => note.LeftHandFinger = Fingers.Thumb },
        { "barre fret 5", (beat, _) => (beat.BarreShape, beat.BarreFret) = (BarreShape.Full, 5) },
        { "half barre fret 5", (beat, _) => (beat.BarreShape, beat.BarreFret) = (BarreShape.Half, 5) },
        { "text: slowly", (beat, _) => beat.Text = "slowly" },
        { "palm mute, bend", (_, note) => (note.IsPalmMute, note.BendType) = (true, BendType.Bend) },
    };

    [Theory]
    [MemberData(nameof(Marks))]
    public void Spoken_NamesThePlayingMarksLast(string words, Action<Beat, Note> mark) =>
        // A harmonic sounds another note, so the name is left open here.
        Assert.Matches($"^Bar 1, beat 1, string 6, fret 3, quarter note, [A-G]( sharp| flat)?, {words}$", SpokenWith(mark));

    [Fact]
    public void Spoken_OfANoteWithoutMarks_IsAsBefore_AndNoFingerIsNotSaid()
    {
        Assert.Equal(PlainNote, SpokenWith((_, _) => { }));
        Assert.Equal(PlainNote, SpokenWith((_, note) => note.LeftHandFinger = Fingers.NoOrDead));
    }

    [Fact]
    public void Spoken_FingerNumber_CountsTheThumbAsOneOnAPianoOrOrganSound()
    {
        Assert.EndsWith(", finger 1", SpokenWith((_, note) => note.LeftHandFinger = Fingers.Thumb, program: 0), StringComparison.Ordinal);
        Assert.EndsWith(", finger 2", SpokenWith((_, note) => note.LeftHandFinger = Fingers.IndexFinger, program: 16), StringComparison.Ordinal);
    }

    [Fact]
    public void Spoken_SaysTheChordName_AfterTheText()
    {
        var sentence = SpokenWith((beat, _) =>
        {
            var chord = new Chord { Name = "Am" };
            beat.Voice.Bar.Staff.AddChord("am", chord);
            beat.ChordId = "am";
            beat.Text = "slowly";
        });

        Assert.Equal($"{PlainNote}, text: slowly, chord Am", sentence);
    }

    [Fact]
    public void Spoken_WhenOnlyTheStringChanged_StillEndsWithTheMarks()
    {
        var score = TestSongs.FromAlphaTex("\\track \"A\" :4 (3.6 2.5) r r r |");
        var notes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        notes.First(note => note.Fret == 2).IsPalmMute = true;
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 0, 0, 1);
        var before = SpokenPlace.Of(cursor);

        cursor.StringUp();

        Assert.EndsWith("bar 1, beat 1, palm mute", SpokenCursor.Sentence(score, cursor, before), StringComparison.Ordinal);
    }

    [Fact]
    public void Spoken_SaysAnAccentOnADrumHit()
    {
        var score = TestSongs.FromAlphaTex("\\track \"Drums\" \\instrument percussion :4 38 r r r |");
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        note.Accentuated = AccentuationType.Normal;
        var cursor = new EditorCursor(score, 0, StaffKind.Standard, 0, 0);
        cursor.MoveTo(note.Beat, StaffKind.Standard, null, EditorCursor.SoundOf(note));

        Assert.EndsWith(", accent", SpokenCursor.Sentence(score, cursor), StringComparison.Ordinal);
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
        // alphaTex gives the track only the drums it uses, a short list, where the tom would be a piece: the built-in list is added behind them.
        var builtInList = Stage2.KitMapWindowTests.OpenNewDrums().Score.Tracks[1].PercussionArticulations.ToList();
        builtInList.ForEach(score.Tracks[0].PercussionArticulations.Add);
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


    [Fact]
    public void Status_WhileTheSongPlays_SpeaksNoPlace_AndTheLastPlaceComesAtPause()
    {
        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);

        var playing = toolbar.Status(isPlaying: true);
        Assert.Equal("", playing.Spoken);
        Assert.Equal("Bar 1 of " + screen.Score.MasterBars.Count, playing.Bar);
        Assert.Equal("Beat 1", playing.Beat);
        Assert.NotEqual("", playing.Position);
        Assert.Equal("Bar 1, beat 1, string 6, fret 0, quarter note, E, chord of 2", toolbar.Status().Spoken);

        toolbar.Status(isPlaying: true);
        screen.Cursor.NextBeat();
        Assert.Equal("", toolbar.Status(isPlaying: true).Spoken);
        screen.Cursor.NextBeat();
        Assert.Equal("", toolbar.Status(isPlaying: true).Spoken);
        string heard = toolbar.Status().Spoken;

        Assert.StartsWith("Bar 1, beat 3, string 6", heard);
    }

    // ----- The chosen string and staff stay over a visit to another track (R13-P08-001) -----

    private const string GuitarBassAndKeys =
        "\\track \"Guitar\" :4 1.6 1.6 1.6 1.6 | \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 0.4 0.4 0.4 | \\track \"Keys\" \\instrument piano :4 C4 C4 C4 C4 |";
    private const int Guitar = 0;
    private const int Bass = 1;
    private const int Keys = 2;
    private const int MiddleCPitch = 60;

    private static Beat FirstBeatOf(Score score, int track) => score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats[0];

    [Theory]
    [InlineData(Bass, 4)]
    [InlineData(Keys, 1)]
    public void TheChosenString_ComesBackAfterATrackWithFewerStrings(int otherTrack, int shownThere)
    {
        var cursor = new EditorCursor(TestSongs.FromAlphaTex(GuitarBassAndKeys), Guitar, StaffKind.Tab, 0, 0, stringNumber: 6);

        cursor.GoToTrack(otherTrack);
        Assert.Equal(shownThere, cursor.StringNumber);
        cursor.GoToTrack(Guitar);

        Assert.Equal(6, cursor.StringNumber);
    }

    [Theory]
    [InlineData(true, 4)]
    [InlineData(false, 3)]
    public void UpOrDownInTheBass_MakesTheShownStringTheChoice(bool goesUp, int expected)
    {
        var cursor = new EditorCursor(TestSongs.FromAlphaTex(GuitarBassAndKeys), Guitar, StaffKind.Tab, 0, 0, stringNumber: 6);
        cursor.GoToTrack(Bass);

        if (goesUp)
        {
            cursor.StringUp();
        }
        else
        {
            cursor.StringDown();
        }

        Assert.Equal(expected, cursor.StringNumber);
        cursor.GoToTrack(Guitar);
        Assert.Equal(expected, cursor.StringNumber);
    }

    [Fact]
    public void AClickInThePianoTrack_IsNoChoiceOfStaffOrString()
    {
        var score = TestSongs.FromAlphaTex(GuitarBassAndKeys);
        var cursor = new EditorCursor(score, Guitar, StaffKind.Tab, 0, 0, stringNumber: 6);

        cursor.MoveTo(FirstBeatOf(score, Keys), StaffKind.Standard, null, MiddleCPitch);
        cursor.GoToTrack(Guitar);

        Assert.Equal((StaffKind.Tab, 6), (cursor.Kind, cursor.StringNumber));
    }

    [Fact]
    public void AClickOnAStringTheTrackHas_IsStillAChoice()
    {
        var score = TestSongs.FromAlphaTex(GuitarBassAndKeys);
        var cursor = new EditorCursor(score, Guitar, StaffKind.Tab, 0, 0, stringNumber: 6);

        cursor.MoveTo(FirstBeatOf(score, Bass), StaffKind.Tab, 2, null);
        cursor.GoToTrack(Guitar);

        Assert.Equal(2, cursor.StringNumber);
    }

    [Fact]
    public void UndoAndRedoInThePianoTrack_KeepTheChosenStringAndStaff()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(GuitarBassAndKeys), "", SongPlace.New, [], []));
        screen.Cursor.MoveTo(FirstBeatOf(screen.Score, Guitar), StaffKind.Tab, 6, null);
        screen.Cursor.GoToTrack(Keys);
        Assert.True(screen.Apply(new SetBeatTextCommand(new BeatPosition(Keys, 0, 0, 0, 0), "soft")).Success);

        Assert.True(screen.Undo().Success);
        screen.Cursor.GoToTrack(Guitar);
        Assert.Equal((StaffKind.Tab, 6), (screen.Cursor.Kind, screen.Cursor.StringNumber));

        screen.Cursor.GoToTrack(Keys);
        Assert.True(screen.Redo().Success);
        screen.Cursor.GoToTrack(Guitar);
        Assert.Equal((StaffKind.Tab, 6), (screen.Cursor.Kind, screen.Cursor.StringNumber));
    }

    // ----- The same moment after an edit (R17-W22-001) -----

    private const int HalfBar = 1920;

    // A half rest, then two quarters on the G string.
    private const string RestAndQuarters = "r.2 5.3.4 7.3 | r.1 |";

    private static EditorScreen CursorOn(string bars, int beat)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . " + bars), "", SongPlace.New, [], []));
        screen.Cursor.Restore(screen.Cursor.Place with { Bar = 0, Beat = beat });
        return screen;
    }

    private static RollChangeCommand EighthAtTheStart(int voice = 0) =>
        new(0, 0, voice, [], [new RollNoteChange(0, 480, 480, 60)], "Add note", 480);

    private static void AssertDone(EditResult result) => Assert.True(result.Success, result.Message);

    /// <summary>The beat under the cursor as "start in the bar:frets", with "g" for a grace note.</summary>
    private static string Under(EditorScreen screen)
    {
        var beat = screen.Cursor.CurrentBeat!;
        var sounding = beat.GraceType == GraceType.None ? beat : beat.Voice.Beats.Skip((int)beat.Index).First(other => other.GraceType == GraceType.None);
        string grace = beat.GraceType == GraceType.None ? "" : "g";
        return $"{TupletTime.StartInBar(sounding)}:{grace}{string.Join(",", beat.Notes.Select(note => (int)note.Fret))}";
    }

    [Fact]
    public void AnEditThatMakesMoreBeatsBefore_LeavesTheCursorAtItsMoment_AlsoAfterUndoAndRedo()
    {
        using var screen = CursorOn(RestAndQuarters, 1);

        AssertDone(screen.Apply(EighthAtTheStart()));
        Assert.Equal("1920:5", Under(screen));
        AssertDone(screen.Undo());
        Assert.Equal("1920:5", Under(screen));
        AssertDone(screen.Redo());
        Assert.Equal("1920:5", Under(screen));
    }

    [Fact]
    public void ACursorAtTheEnd_StaysThereThroughAnEdit()
    {
        using var screen = CursorOn(RestAndQuarters, 0);
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();

        AssertDone(screen.Apply(EighthAtTheStart()));

        Assert.True(screen.Cursor.IsAtEnd);
    }

    [Fact]
    public void AnEditInAnotherBar_LeavesTheCursorWhereItIs()
    {
        using var screen = CursorOn(RestAndQuarters, 2);

        AssertDone(screen.Apply(new SetFretCommand(new BeatPosition(0, 0, 1, 0, 0), 1, 3)));

        Assert.Equal((0, 2), Spot(screen.Cursor));
    }

    [Fact]
    public void ABeatThatTheChangeTookAway_GivesTheBeatBeforeIt()
    {
        using var screen = CursorOn(RestAndQuarters, 2);
        var first = new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), 4);
        var second = new SelectedItem(new BeatPosition(0, 0, 0, 0, 2), 4);

        AssertDone(screen.Apply(new RollChangeCommand(
            0, 0, 0, [first, second], [new RollNoteChange(HalfBar, HalfBar, HalfBar, 60, first)], "Join", 480)));

        Assert.Equal("1920:5", Under(screen));
    }

    [Fact]
    public void ASecondVoice_KeepsItsMomentToo()
    {
        using var screen = CursorOn("r.2 5.3.4 7.3 | r.1 | \\voice r.2 r.4 3.5 | r.1 |", 0);
        screen.Cursor.SetVoice(2);
        screen.Cursor.Restore(screen.Cursor.Place with { Beat = 2 });

        AssertDone(screen.Apply(EighthAtTheStart(voice: 1)));

        Assert.Equal("2880:3", Under(screen));
    }

    [Theory]
    [InlineData("r.2 5.3.4{gr} 7.3 8.3 | r.1 |")]
    [InlineData("r.2 5.3.4{gr} 6.3{gr} 7.3 8.3 | r.1 |")]
    public void ACursorOnAGraceNote_StaysOnIt(string bars)
    {
        using var screen = CursorOn(bars, 1);

        AssertDone(screen.Apply(new SetFretCommand(new BeatPosition(0, 0, 0, 0, 1), 4, 9)));
        Assert.Equal("1920:g9", Under(screen));
        AssertDone(screen.Apply(new SplitCommand([new BeatPosition(0, 0, 0, 0, 0)])));
        Assert.Equal("1920:g9", Under(screen));
        AssertDone(screen.Undo());
        Assert.Equal("1920:g9", Under(screen));
        AssertDone(screen.Redo());
        Assert.Equal("1920:g9", Under(screen));
    }

    [Fact]
    public void DeletingTheOnlyGraceNote_PutsTheCursorOnItsMainNote()
    {
        using var screen = CursorOn("r.2 5.3.4{gr} 7.3 8.3 | r.1 |", 1);

        AssertDone(screen.Apply(new DeleteSelectionCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null)])));

        Assert.Equal("1920:7", Under(screen));
    }

    [Fact]
    public void AGraceNoteAddedToTheNoteUnderTheCursor_LeavesTheCursorOnTheNote()
    {
        using var screen = CursorOn(RestAndQuarters, 1);

        AssertDone(screen.Apply(new GraceNoteCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), 4)])));

        Assert.Equal("1920:5", Under(screen));
    }

    [Fact]
    public void ACursorInATuplet_StaysOnItsNote()
    {
        using var screen = CursorOn("r.2 5.3.8{tu 3} 6.3.8{tu 3} 7.3.8{tu 3} 8.3.4 | r.1 |", 2);

        AssertDone(screen.Apply(EighthAtTheStart()));

        Assert.Equal("2240:6", Under(screen));
    }

    [Fact]
    public void AtTheEnd_TheSoundChangeNamesTheLastBar_AndPutsItThere()
    {
        using var screen = ScreenWithTheCursorAtTheEnd();
        var values = ToolValues.Defaults(TrackTools.SoundChangeFields).With("sound", "Violin");

        Assert.Contains("plays Violin from bar 2 ", TrackTools.SoundChangePreview(screen, values), StringComparison.Ordinal);
        Assert.True(TrackTools.RunSoundChange(screen, values).Success);

        Assert.Contains(screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Automations, mark => mark.Type == AutomationType.Instrument && mark.Value == 40);
        Assert.Equal([("sound", "Violin")], TrackTools.SoundChangeStartWith(screen));
    }

    [Fact]
    public void AtTheEndOfAOneBarSong_TheSoundChangeSaysTheFirstBarHasTheTracksOwnSound()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 r r r |");
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(900, 500, 1);
        for (int beat = 0; beat < 4; beat++)
        {
            screen.Cursor.NextBeat();
        }

        Assert.True(screen.Cursor.IsAtEnd);
        var values = ToolValues.Defaults(TrackTools.SoundChangeFields).With("sound", "Violin");

        Assert.Equal("The first bar has the track's own sound: change it with Sound in the track's menu.", TrackTools.SoundChangePreview(screen, values));
        Assert.Empty(TrackTools.SoundChangeStartWith(screen));
    }

    // ----- Undo and Redo bring the cursor back to the voice of the change (R6-G06-005) -----

    private const string QuartersOverEighths = "5.3.4 5.3 5.3 5.3 | r.1 | \\voice :8 3.5 3.5 3.5 3.5 3.5 3.5 3.5 3.5 | r.1 |";

    [Theory]
    [InlineData(1, 4)]
    [InlineData(0, 2)]
    public void UndoAndRedo_PutTheCursorOnTheBeatAndTheVoiceOfTheChange(int voice, int beat)
    {
        using var screen = CursorOn(QuartersOverEighths, 0);
        screen.Cursor.SetVoice(voice + 1);
        screen.Cursor.Restore(screen.Cursor.Place with { Beat = beat });
        AssertDone(screen.Apply(new SetFretCommand(new BeatPosition(0, 0, 0, voice, beat), voice == 0 ? 4 : 2, 7)));
        int otherVoice = voice == 0 ? 2 : 1;
        screen.Cursor.SetVoice(otherVoice);

        AssertDone(screen.Undo());
        Assert.Equal((voice, beat), (screen.Cursor.ActiveVoice, screen.Cursor.Beat));

        screen.Cursor.SetVoice(otherVoice);
        AssertDone(screen.Redo());
        Assert.Equal((voice, beat), (screen.Cursor.ActiveVoice, screen.Cursor.Beat));
    }

    [Theory]
    [InlineData(":16", 3, "triplet sixteenth note")]
    [InlineData(":16", 5, "quintuplet sixteenth note")]
    [InlineData(":16", 6, "sextuplet sixteenth note")]
    [InlineData(":16", 7, "septuplet sixteenth note")]
    [InlineData(":16", 9, "9 in the time of 8 sixteenth note")]
    public void Spoken_OfAGroup_NamesItByItsNumber(string length, int notes, string expected)
    {
        string group = string.Concat(Enumerable.Repeat($"3.6 {{tu {notes.ToString(System.Globalization.CultureInfo.InvariantCulture)}}} ", notes));

        Assert.Contains($"fret 3, {expected}, G", Spoken($"{length} {group}|", 0, 0), StringComparison.Ordinal);
    }

    [Fact]
    public void Spoken_OfAGraceNote_SaysGraceNoteAndNoLength()
    {
        const string graced = ":4 3.6.8{gr} 5.6.4 r r r |";

        Assert.Contains("fret 3, grace note, G", Spoken(graced, 0, 0), StringComparison.Ordinal);
        Assert.Contains("fret 5, quarter note, A", Spoken(graced, 0, 1), StringComparison.Ordinal);
    }
}
