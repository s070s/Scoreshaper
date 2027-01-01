using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// Refret selected notes (SS-ED4-REFRET): every selected note keeps its sounding pitch note by note, lands inside the string range and fret area, one undo step;
/// a beat that does not fit stays and the message counts it; a refusal leaves the song as it was; the tool has no key.
/// </summary>
public class TrackToolsRefretTests
{
    private const string Header = "\\title \"T\" . ";

    // Standard tuning, Guitar Pro string numbers: 0.3 = G3 (55), 2.3 = A3 (57), the chord (0.2 0.1) = B3 + E4 (59, 64), 5.4 = G3 (55) on the D string.
    private const string HighNotes = Header + "\\track \"A\" :4 0.3 2.3 (0.2 0.1) 5.4 |";
    private const string LowAndHigh = Header + "\\track \"A\" :4 0.6 0.3 2.3 7.4 |";
    private const string Special = Header + "\\track \"A\" :4 0.3 5.3 {nh} 2.3 -.3 |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, params (string Key, string Text)[] settings)
    {
        var tool = EditorTools.Registry.ForId("refret")!;
        var values = settings.Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return tool.Run(screen, values);
    }

    private static List<Beat> Beats(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();

    private static List<Note> Notes(EditorScreen screen) => [.. Beats(screen).SelectMany(beat => beat.Notes)];

    private static void SelectAll(EditorScreen screen) => screen.Selection.SelectNotes(Notes(screen));

    private static List<int> Pitches(EditorScreen screen) => [.. Notes(screen).Select(note => (int)note.RealValue)];

    /// <summary>The string as Guitar Pro numbers it (1 = the highest) and the fret of each note.</summary>
    private static List<(int String, int Fret)> Places(EditorScreen screen) =>
        [.. Notes(screen).Select(note => (6 - (int)note.String + 1, (int)note.Fret))];

    private static Dictionary<string, string> Content(EditorScreen screen) => EditTestHelper.SavedContent(screen.Score);

    [Theory]
    [InlineData(HighNotes, "6")]
    [InlineData(Header + "\\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 B0 :4 0.4 r r r |", "5")]
    public void TheWindowOpensOnEveryStringOfTheCursorsTrack(string song, string lowest)
    {
        var screen = Open(song);
        SelectAll(screen);
        var tool = EditorTools.Registry.ForId("refret")!;

        var start = tool.StartWith!(screen);
        var values = start.Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));

        Assert.Equal([("highestString", "1"), ("lowestString", lowest)], start);
        Assert.Contains($"use strings 1 to {lowest},", tool.Preview!(screen, values), StringComparison.Ordinal);
    }

    [Fact]
    public void Refret_KeepsEveryPitchNoteByNote_OnTheStringsOfTheRange_AsOneUndoStep()
    {
        var screen = Open(HighNotes);
        var before = Content(screen);
        var pitches = Pitches(screen);
        SelectAll(screen);

        var result = Run(screen, ("highestString", "4"), ("lowestString", "6"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(pitches, Pitches(screen));
        Assert.All(Places(screen), place => Assert.InRange(place.String, 4, 6));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
        Assert.Equal(pitches, Pitches(screen));
        var redone = screen.Redo();
        Assert.True(redone.Success, redone.Message);
        Assert.Equal(pitches, Pitches(screen));
        Assert.All(Places(screen), place => Assert.InRange(place.String, 4, 6));
    }

    [Fact]
    public void Refret_ToAFretArea_PutsEveryNoteInsideIt_AtTheSamePitch()
    {
        var screen = Open(HighNotes);
        var pitches = Pitches(screen);
        SelectAll(screen);

        var result = Run(screen, ("lowestFret", "5"), ("highestFret", "9"));

        // Frets 5 to 9 hold every note: G3 and A3 on the D string, B3 on the D string, E4 on the G string.
        Assert.True(result.Success, result.Message);
        Assert.Equal(pitches, Pitches(screen));
        Assert.All(Places(screen), place => Assert.InRange(place.Fret, 5, 9));
    }

    [Fact]
    public void Refret_LeavesABeatThatDoesNotFit_AndSaysHowManyNotesStayed()
    {
        var screen = Open(HighNotes);
        var pitches = Pitches(screen);
        SelectAll(screen);
        var chordBefore = Beats(screen)[2].Notes.Select(note => ((int)note.String, (int)note.Fret)).ToList();

        // On strings 4 to 6 with frets up to 12 the single notes fit (G3 and A3 on the D string), the chord B3 + E4 does not.
        var result = Run(screen, ("highestString", "4"), ("lowestString", "6"), ("highestFret", "12"));

        Assert.True(result.Success, result.Message);
        Assert.Contains("2 notes found no place and stayed", result.Message, StringComparison.Ordinal);
        Assert.Equal(pitches, Pitches(screen));
        Assert.Equal(chordBefore, Beats(screen)[2].Notes.Select(note => ((int)note.String, (int)note.Fret)).ToList());
        Assert.Equal([(4, 5), (4, 7)], Places(screen).Take(2).ToList());
    }

    // String 5 is the A string: a tied note there, beside a note on string 4 (the D string).
    private const string WithHeldNote = Header + "\\track \"A\" :4 12.5 (14.4 -.5) 3.2 r |";

    private static List<(int String, int Fret)> Chord(EditorScreen screen) =>
        [.. Beats(screen)[1].Notes.Select(note => (6 - (int)note.String + 1, (int)note.Fret)).Order()];

    private static void SelectChord(EditorScreen screen, bool withTheNextBeat) =>
        screen.Selection.SelectNotes([.. Beats(screen)[1].Notes, .. withTheNextBeat ? Beats(screen)[2].Notes : []]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Refret_BesideAHeldNote_TakesThePlaceTheHandCanHold(bool isSeveralBeats)
    {
        var screen = Open(WithHeldNote);
        var before = Content(screen);
        SelectChord(screen, isSeveralBeats);

        var result = Run(screen, ("lowestFret", "5"), ("highestFret", "9"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(3, 9), (5, 12)], Chord(screen));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Refret_BesideAHeldNote_LeavesTheChordWhenNoPlaceIsPlayable_AndCountsIt(bool isSeveralBeats)
    {
        var screen = Open(WithHeldNote);
        SelectChord(screen, isSeveralBeats);

        var result = Run(screen, ("lowestFret", "5"), ("highestFret", "8"));

        Assert.Equal([(4, 14), (5, 12)], Chord(screen));
        Assert.Contains(isSeveralBeats ? "1 tied note or harmonic stayed, 1 note found no place and stayed." : "No note could move", result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("7.5 (9.4 -.5)", 4, 9, 7)]
    [InlineData("0.5 (14.4 -.5)", 2, 5, 0)]
    public void Refret_AChordThatStaysPlayable_OrIsHeldByAnOpenString(string beats, int stringNumber, int fret, int heldFret)
    {
        var screen = Open(Header + "\\track \"A\" :4 " + beats + " r r |");
        screen.Selection.SelectNotes([.. Beats(screen)[1].Notes]);

        Run(screen, ("lowestFret", "5"), ("highestFret", "9"));

        Assert.Equal([(stringNumber, fret), (5, heldFret)], Chord(screen));
    }

    [Fact]
    public void Refret_IsRefused_WhenNoNoteCanMove_AndTheSongIsAsItWas()
    {
        var screen = Open(LowAndHigh);
        var before = Content(screen);
        screen.Selection.SelectNotes([Notes(screen)[0]]);

        // E2 is below the highest three strings.
        var result = Run(screen, ("highestString", "1"), ("lowestString", "3"));

        Assert.False(result.Success);
        Assert.Contains("No note could move", result.Message, StringComparison.Ordinal);
        Assert.Equal(before, Content(screen));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Refret_IsRefused_ForARangeTheWrongWayRound_AndForNothingSelected()
    {
        var screen = Open(HighNotes);
        var before = Content(screen);
        SelectAll(screen);

        var wrongWayRound = Run(screen, ("highestString", "5"), ("lowestString", "2"));
        var wrongFrets = Run(screen, ("lowestFret", "9"), ("highestFret", "3"));
        screen.Selection.Clear();
        var nothing = Run(screen);

        Assert.False(wrongWayRound.Success);
        Assert.Contains("lower number", wrongWayRound.Message, StringComparison.Ordinal);
        Assert.False(wrongFrets.Success);
        Assert.False(nothing.Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void Refret_LeavesHarmonicsAndTiedNotes_AndCountsThem()
    {
        var screen = Open(Special);
        var pitches = Pitches(screen);
        SelectAll(screen);

        var result = Run(screen, ("highestString", "4"), ("lowestString", "6"));

        Assert.True(result.Success, result.Message);
        Assert.Contains("tied notes or harmonics stayed.", result.Message, StringComparison.Ordinal);
        Assert.Equal(pitches, Pitches(screen));
        Assert.Equal(5, Notes(screen)[1].Fret);
        Assert.Equal(HarmonicType.Natural, Notes(screen)[1].HarmonicType);
    }

    [Fact]
    public void Refret_IsAToolOfTheStringsGroup_WithNoKey()
    {
        var tool = EditorTools.Registry.ForId("refret")!;

        Assert.Equal(TuningTool.Group, tool.Group);
        Assert.Equal("Refret selected notes", tool.Label);
        Assert.Equal("", EditorKeys.ShortcutOf(tool.Action));
    }

    [Fact]
    public void Refret_AChordWithADeadNote_MovesTheSoundingNote_AndTheDeadNoteStays()
    {
        var screen = Open(Header + "\\track \"A\" :4 (x.6 0.3) r r r |");
        var before = Content(screen);
        SelectAll(screen);

        var result = Run(screen, ("lowestFret", "5"), ("highestFret", "9"));

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("could not move", result.Message, StringComparison.Ordinal);
        var places = Places(screen);
        Assert.Contains((4, 5), places);
        Assert.Contains(6, places.Select(place => place.String));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void Refret_DeadNotesInsideTheStringRange_StayWhereTheyAre()
    {
        var screen = Open(Header + "\\track \"A\" :4 (x.4 x.5 x.6) r r r |");
        var places = Places(screen);
        SelectAll(screen);

        var result = Run(screen, ("lowestFret", "0"), ("highestFret", "4"));

        Assert.Equal("The selected notes are already as the string range and fret area ask, so nothing was changed.", result.Message);
        Assert.Equal(places, Places(screen));
    }

    [Fact]
    public void Refret_DeadNotesOutsideTheStringRange_GoToItsFreeStringsAtFretZero()
    {
        var screen = Open(Header + "\\track \"A\" :4 (x.4 x.5 x.6) r r r |");
        var before = Content(screen);
        SelectAll(screen);

        var result = Run(screen, ("highestString", "1"), ("lowestString", "3"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(1, 0), (2, 0), (3, 0)], Places(screen).Order());
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void Refret_OfSeveralBeats_ChoosesTheStringsTogether_NearTheStartOfTheNeck()
    {
        // A4 F4 D4 D#4 C4 G3 D4 D#4, written high up on the lower strings.
        var screen = Open(Header + "\\track \"A\" :8 14.3 10.3 12.4 13.4 10.4 10.5 12.4 13.4 |");
        var before = Content(screen);
        var pitches = Pitches(screen);
        SelectAll(screen);

        var result = Run(screen);

        Assert.True(result.Success, result.Message);
        Assert.Equal(pitches, Pitches(screen));
        Assert.All(Places(screen), place => Assert.InRange(place.Fret, 0, 5));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Theory]
    [InlineData(":4 0.3 -.3 r r |", 6, "Refret leaves tied notes and harmonics where they are, so nothing was changed.")]
    [InlineData(":4 0.3 -.3 0.6 r |", 6,
        "The other selected notes are already as the string range and fret area ask, and Refret leaves tied notes and harmonics where they are, so nothing was changed.")]
    [InlineData(":4 0.3 -.3 0.6 r |", 3, "No note could move inside that string range and fret area, so nothing was changed.")]
    public void Refret_SaysWhyNothingMoved(string bar, int lowestString, string sentence)
    {
        var screen = Open(Header + "\\track \"A\" " + bar);
        SelectAll(screen);

        var result = Run(screen, ("lowestString", lowestString.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
    }

    [Fact]
    public void Refret_CountsTiedNotesAndNotesWithoutAPlaceApart()
    {
        var screen = Open(Header + "\\track \"A\" :8 0.3 -.3 5.4 0.6 0.5 0.4 r r |");
        SelectAll(screen);

        var result = Run(screen, ("highestString", "1"), ("lowestString", "3"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("1 note moved to another string or fret and keeps its pitch. 2 tied notes or harmonics stayed, 3 notes found no place and stayed.", result.Message);
    }

    /// <summary>For each note with Let ring, how long it sounds: up to the next note on its string, else to the end of the bar.</summary>
    private static List<int> RingLengths(EditorScreen screen) => [.. Notes(screen).Where(note => note.IsLetRing).Select(note =>
    {
        var next = Beats(screen).Skip((int)note.Beat.Index + 1).FirstOrDefault(beat => beat.Notes.Any(other => other.String == note.String));
        int end = next is null ? (int)note.Beat.Voice.Bar.MasterBar.CalculateDuration() : (int)next.PlaybackStart;
        return end - (int)note.Beat.PlaybackStart;
    })];

    [Fact]
    public void Refret_KeepsEveryRingingNoteAsLong()
    {
        var screen = Open(Header + "\\track \"A\" \\ts 5 4 :8 9.6{lr} 7.5{lr} 11.4{lr} 8.3{lr} 0.2{lr} 0.1{lr} 0.2{lr} 8.3{lr} 11.4{lr} 7.5{lr} |");
        var lengths = RingLengths(screen);
        var pitches = Pitches(screen);
        SelectAll(screen);

        var result = Run(screen);

        Assert.DoesNotContain("earlier", result.Message, StringComparison.Ordinal);
        Assert.Equal(pitches, Pitches(screen));
        Assert.All(RingLengths(screen).Zip(lengths), pair => Assert.True(pair.First >= pair.Second));
    }

    [Fact]
    public void Refret_WithMoreRingingNotesThanStrings_MovesThemAll_AndSaysHowManyStopEarlier_AsOneUndoStep()
    {
        var screen = Open(Header + "\\track \"A\" :4 0.1{lr} 0.2{lr} 0.3{lr} 0.4{lr} |");
        var before = Content(screen);
        SelectAll(screen);

        var result = Run(screen, ("highestString", "4"), ("lowestString", "6"));

        Assert.True(result.Success, result.Message);
        Assert.All(Places(screen), place => Assert.InRange(place.String, 4, 6));
        Assert.EndsWith("1 ringing note now stops earlier, because its string is needed.", result.Message, StringComparison.Ordinal);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void Refret_AHighOpenStringOverFrettedNotes_IsAlreadyAsAsked()
    {
        var screen = Open(Header + "\\track \"A\" \\tuning E4 B3 G3 D3 A2 E2 B1 :4 12.1 (14.2 11.3 0.1 12.4) r r |");
        var places = Places(screen);
        screen.Selection.SelectNotes([.. Beats(screen)[1].Notes]);

        var result = Run(screen, ("lowestFret", "0"), ("highestFret", "24"));

        Assert.Equal("The selected notes are already as the string range and fret area ask, so nothing was changed.", result.Message);
        Assert.Equal(places, Places(screen));
    }
}
