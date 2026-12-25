using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// The marks of a beat when the roll moves notes: a plain note that joins leaves them there (R1-C10-008), they go along with their note
/// (R3-D03-009), a barre line only with its whole beat or onto an empty one, and a dead slap stays where it is (R4-E14-005).
/// </summary>
public class RollMovedBeatMarkTests
{
    private const int LowPitch = 48; // "3.5"
    private const int MarkedPitch = 60; // "5.3"

    private static EditorScreen SongOf(string bars) => Screen(bars);

    private static List<Beat> BeatsOf(Score score, int voice = 0) => [.. score.Tracks[0].Staves[0].Bars[0].Voices[voice].Beats];

    private static void Mark(Beat beat, string mark)
    {
        switch (mark)
        {
            case "tremolo": beat.TremoloPicking = new TremoloPickingEffect { Marks = 3 }; break;
            case "tap": beat.Tap = true; break;
            case "slap": beat.Slap = true; break;
            case "pop": beat.Pop = true; break;
            case "whammy":
                beat.WhammyBarType = WhammyType.Dive;
                beat.WhammyBarPoints = new List<BendPoint> { new(0, 0), new(60, -4) };
                break;
            case "vibrato": beat.Vibrato = VibratoType.Slight; break;
            case "brush": beat.BrushType = BrushType.BrushDown; break;
            case "pickstroke": beat.PickStroke = PickStroke.Down; break;
            case "fade": beat.Fade = FadeType.FadeIn; break;
            case "golpe": beat.Golpe = GolpeType.Thumb; break;
            case "rasgueado": beat.Rasgueado = Enum.GetValues<Rasgueado>()[1]; break;
            case "wah": beat.WahPedal = WahPedal.Open; break;
            case "barre":
                beat.BarreShape = BarreShape.Full;
                beat.BarreFret = 3;
                break;
            default: throw new ArgumentOutOfRangeException(nameof(mark), mark);
        }
    }

    private static string MarksOf(Beat beat) =>
        $"{beat.TremoloPicking?.Marks}|{beat.Tap}|{beat.Slap}|{beat.Pop}|{beat.WhammyBarType}|{beat.Vibrato}|{beat.BrushType}|{beat.PickStroke}|"
        + $"{beat.Fade}|{beat.Golpe}|{beat.Rasgueado}|{beat.WahPedal}|{beat.BarreShape}{(int)beat.BarreFret}";

    private static void Move(EditorScreen screen, int grid, int direction, params SelectedItem[] items)
    {
        var context = new RollKeyContext(0, 0, 0, false, grid, default);
        ApplyAndCheckUndo(screen, RollKeyEdits.MoveInTime(ModelOf(screen), items, context, direction, false).Command);
    }

    /// <summary>The ticks of the beats of the first bar that have one of the marks of an unmarked beat changed.</summary>
    private static List<long> MarkedTicks(Score score)
    {
        string plain = MarksOf(new Beat());
        var ticks = new List<long>();
        double cursor = 0;
        foreach (var beat in BeatsOf(score))
        {
            if (MarksOf(beat) != plain)
            {
                ticks.Add((long)Math.Round(cursor));
            }

            cursor += beat.DisplayDuration;
        }

        return ticks;
    }

    [Theory]
    [InlineData("tremolo")]
    [InlineData("tap")]
    [InlineData("slap")]
    [InlineData("pop")]
    [InlineData("whammy")]
    [InlineData("vibrato")]
    [InlineData("brush")]
    [InlineData("pickstroke")]
    [InlineData("fade")]
    [InlineData("golpe")]
    [InlineData("rasgueado")]
    [InlineData("wah")]
    [InlineData("barre")]
    public void APlainNoteThatJoinsAMarkedBeat_BelowOrAbove_LeavesTheMarkThere(string mark)
    {
        foreach (string joining in new[] { "3.5", "3.1" })
        {
            var screen = SongOf($":4 5.3 {joining} r r | r |");
            Mark(BeatsOf(screen.Score)[0], mark);
            string marked = MarksOf(BeatsOf(screen.Score)[0]);
            var plain = ModelOf(screen).NotesInBar(0).Single(note => note.Start == Quarter).Item;

            Move(screen, Quarter, -1, plain);

            var first = BeatsOf(screen.Score)[0];
            Assert.Equal(2, first.Notes.Count);
            Assert.Equal(marked, MarksOf(first));
        }
    }

    [Theory]
    [InlineData("golpe")]
    [InlineData("rasgueado")]
    [InlineData("wah")]
    [InlineData("barre")]
    public void AMark_GoesAlongWithItsNote_AndStaysWhenAnotherNoteMoves(string mark)
    {
        var screen = SongOf(":4 r 5.3 r 3.5 | r |");
        Mark(BeatsOf(screen.Score)[1], mark);

        Move(screen, 480, 1, ItemOf(screen, MarkedPitch));
        Assert.Equal([1440], MarkedTicks(screen.Score));

        Move(screen, 480, 1, ItemOf(screen, LowPitch));
        Assert.Equal([1440], MarkedTicks(screen.Score));
    }

    [Theory]
    [InlineData(1920, new long[] { 0 })] // one note of the chord onto a beat with a note: the barre line stays
    [InlineData(960, new long[] { 0, 960 })] // one note of the chord onto a rest: the barre line goes with it too
    public void ABarreLine_WithOneNoteOfAChord_GoesOnlyOntoAnEmptyBeat(int moveBy, long[] barres)
    {
        var screen = SongOf(":4 (5.3 3.5) r 3.1 r | r |");
        Mark(BeatsOf(screen.Score)[0], "barre");

        Move(screen, moveBy, 1, ItemOf(screen, MarkedPitch));

        Assert.Equal(barres, MarkedTicks(screen.Score));
    }

    [Fact]
    public void ABarreLine_GoesAlongWhenItsWholeBeatMovesOntoANote()
    {
        var screen = SongOf(":4 (5.3 3.5) r 3.1 r | r |");
        Mark(BeatsOf(screen.Score)[0], "barre");

        Move(screen, 1920, 1, ItemOf(screen, MarkedPitch), ItemOf(screen, LowPitch));

        Assert.Equal([1920], MarkedTicks(screen.Score));
    }

    [Fact]
    public void ATiedPieceWithoutTheTremolo_StaysPlainAfterAnotherChange()
    {
        var screen = SongOf(":2 5.3 :4 -.3 r | r |");
        Mark(BeatsOf(screen.Score)[0], "tremolo");

        ApplyAndCheckUndo(screen, Command([NewNote(3 * Quarter, Quarter, LowPitch)], Quarter, default));

        Assert.Null(BeatsOf(screen.Score)[1].TremoloPicking);
        Assert.NotNull(BeatsOf(screen.Score)[0].TremoloPicking);
    }

    // ----- Dead slaps -----

    /// <summary>One text per beat of the first bar, "start+length:pitches, slap or r[tuplet]".</summary>
    private static string Slaps(Score score, int voice = 0)
    {
        var parts = new List<string>();
        double cursor = 0;
        foreach (var beat in BeatsOf(score, voice))
        {
            string rest = beat.DeadSlapped ? "slap" : "r";
            string what = beat.Notes.Count == 0 ? rest : (beat.DeadSlapped ? "slap+" : "") + string.Join(",", beat.Notes.Select(note => (int)note.RealValue));
            string tuplet = IsTuplet(beat) ? "[t]" : "";
            parts.Add($"{Math.Round(cursor)}+{Math.Round(beat.DisplayDuration)}:{what}{tuplet}");
            cursor += beat.DisplayDuration;
        }

        return string.Join(" ", parts);
    }

    private static EditorScreen SlapSong(string bars, params int[] slapped)
    {
        var screen = SongOf(bars);
        foreach (int beat in slapped)
        {
            BeatsOf(screen.Score)[beat].DeadSlapped = true;
        }

        return screen;
    }

    private static void SetLength(EditorScreen screen, long noteStart, int ticks)
    {
        var note = ModelOf(screen).NotesInBar(0).Single(candidate => candidate.Start == noteStart);
        ApplyAndCheckUndo(screen, RollOperations.SetLength(screen.Score, ModelOf(screen), [note.Item], ticks).Command);
    }

    [Theory]
    [InlineData(new[] { 2, 3 }, "0+480:48 480+480:r 960+960:r 1920+960:slap 2880+960:slap")]
    [InlineData(new[] { 2 }, "0+480:48 480+480:r 960+960:r 1920+960:slap 2880+960:r")]
    public void DeadSlaps_StayWhenANoteOfTheBarChanges(int[] slapped, string bar)
    {
        var screen = SlapSong(":4 3.5 r r r | r |", slapped);

        SetLength(screen, 0, 480);

        Assert.Equal(bar, Slaps(screen.Score));
    }

    [Fact]
    public void ANoteHeldOverADeadSlap_ReplacesIt()
    {
        var screen = SlapSong(":4 3.5 r r r | r |", 2);

        SetLength(screen, 0, 2880);

        Assert.Equal("0+2880:48 2880+960:r", Slaps(screen.Score));
    }

    [Fact]
    public void ANoteDrawnOnADeadSlap_IsHeardInTheMidiFile_AndTheSlapIsGone()
    {
        using var rig = new RollSaveRig(":4 3.5 r r r | r |");
        BeatsOf(rig.Score)[2].DeadSlapped = true;

        rig.Apply(RollKeyEdits.Insert(rig.Model(), Keys, 1920, 55, Quarter).Command!);

        Assert.Equal("0+960:48 960+960:r 1920+960:55 2880+960:r", Slaps(rig.Score));
        Assert.Equal("", rig.Save("song.mid", out _));
        var played = RollSaveRig.MidiNotes(File.ReadAllBytes(Path.Combine(rig.FolderPath, "song.mid")));
        Assert.Contains(played, note => note.Time == 1920 && note.Pitch == 55);
    }

    [Theory]
    [InlineData(":8 3.5 {tu 3} r {tu 3} r {tu 3} :4 3.5 r r | r |", new[] { 1, 2 }, "0+320:48[t] 320+320:slap[t] 640+320:slap[t] 960+480:48 1440+480:r 1920+1920:r")]
    [InlineData(":8 r {tu 3} r {tu 3} r {tu 3} :4 3.5 r r | r |", new[] { 0, 1, 2 }, "0+320:slap[t] 320+320:slap[t] 640+320:slap[t] 960+480:48 1440+480:r 1920+1920:r")]
    public void DeadSlapsOfAnUntouchedTriplet_Stay(string bars, int[] slapped, string bar)
    {
        var screen = SlapSong(bars, slapped);

        SetLength(screen, Quarter, 480);

        Assert.Equal(bar, Slaps(screen.Score));
    }

    [Fact]
    public void DeadSlapsOfTheSecondVoice_StayWhenItsOnlyNoteIsDeleted()
    {
        var screen = SongOf(":4 3.5 r r r | r |");
        ApplyAndCheckUndo(screen, new RollChangeCommand(0, 0, 1, [], [NewNote(0, Quarter)], "Add note"));
        var second = BeatsOf(screen.Score, 1);
        foreach (var rest in second.Skip(1))
        {
            rest.DeadSlapped = true;
        }

        string before = Slaps(screen.Score, 1);
        var only = new SelectedItem(new BeatPosition(0, 0, 0, 1, 0), (int)second[0].Notes[0].String);

        ApplyAndCheckUndo(screen, new RollChangeCommand(0, 0, 1, [only], [], "Delete notes"));

        Assert.Equal(before.Replace($"0+960:{OpenLowA}", "0+960:r"), Slaps(screen.Score, 1));
    }

    // ----- A barre line under notes that change their fret -----

    private const string TakenOff = "The barre line in bar 1 was taken off, because its notes moved to other places.";

    private static RollChangeCommand MoveInPitch(EditorScreen screen, int semitones, IReadOnlyList<SelectedItem> items)
    {
        var command = Assert.IsType<RollChangeCommand>(RollKeyEdits.MoveInPitch(ModelOf(screen), items, Keys, semitones).Command);
        ApplyAndCheckUndo(screen, command);
        return command;
    }

    [Theory]
    [InlineData(1, "Full4")]
    [InlineData(-1, "Full2")]
    public void ABarredChord_MovedInPitch_TakesItsBarreLineAlong(int semitones, string barre)
    {
        var screen = SongOf(":4 (3.5 5.4 5.3) r r r | r |");
        Mark(BeatsOf(screen.Score)[0], "barre");

        var command = MoveInPitch(screen, semitones, AllItems(screen));

        var beat = BeatsOf(screen.Score)[0];
        Assert.Equal(barre, $"{beat.BarreShape}{(int)beat.BarreFret}");
        Assert.Equal("", command.Notice);
    }

    [Fact]
    public void ABarredChord_WhoseNotesChangeTheirStrings_LosesItsBarreLine_AndSaysSo()
    {
        var screen = SongOf(":4 (3.5 5.4 5.3) r r r | r |");
        Mark(BeatsOf(screen.Score)[0], "barre");

        var command = MoveInPitch(screen, -4, AllItems(screen));

        Assert.Equal(BarreShape.None, BeatsOf(screen.Score)[0].BarreShape);
        Assert.Equal(TakenOff, command.Notice);
    }

    [Fact]
    public void ABarredChord_WithOneNoteMovedInPitch_KeepsItsBarreLine()
    {
        var screen = SongOf(":4 (3.5 5.4 5.3) r r r | r |");
        Mark(BeatsOf(screen.Score)[0], "barre");

        var command = MoveInPitch(screen, 1, [ItemOf(screen, MarkedPitch)]);

        var beat = BeatsOf(screen.Score)[0];
        Assert.Equal("Full3", $"{beat.BarreShape}{(int)beat.BarreFret}");
        Assert.Equal("", command.Notice);
    }

    [Fact]
    public void ABarredChordHeldOverABarLine_MovedUp_TakesBothBarreLinesAlong()
    {
        var screen = SongOf(":2 r (3.5 5.4) | (-.5 -.4) r |");
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        Mark(bars[0].Voices[0].Beats[1], "barre");
        Mark(bars[1].Voices[0].Beats[0], "barre");

        MoveInPitch(screen, 1, AllItems(screen));

        Assert.Equal(4, (int)bars[0].Voices[0].Beats[1].BarreFret);
        Assert.Equal(4, (int)bars[1].Voices[0].Beats[0].BarreFret);
    }
}
