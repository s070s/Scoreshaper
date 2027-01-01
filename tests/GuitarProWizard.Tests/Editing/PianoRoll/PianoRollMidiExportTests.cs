using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// SS-PR-S2-13: Export selection MIDI (FR-O03), notes only (FR-O10), the choices the window keeps (FR-O21), which tracks (FR-O22) and bends that end on the
/// drawn pitch (FR-O23). The written file is read back with the same MIDI reader the other save tests use.
/// </summary>
public class PianoRollMidiExportTests
{
    private const int Quarter = 960;
    private const int BarTicks = 3840;
    private const int WheelCentre = 8192;
    private const int LeadStringSixOpen = 40;
    private const int BassStringFourOpen = 50;
    private const string ExportToolId = "export-selection-midi";
    private const string TwoTracks = "\\track \"Lead\" :4 0.6 2.6 3.6 0.6 | 5.6 r r r | \\track \"Bass\" :4 0.4 0.4 0.4 0.4 | 0.4 r r r |";

    private static RollMidiExportOptions Options(RollMidiExportRange range = RollMidiExportRange.SelectedNotes, RollMidiExportTracks tracks = RollMidiExportTracks.ActiveTrack, bool notesOnly = false) =>
        new(range, tracks, notesOnly);

    /// <summary>The selection items of the given notes of a track (counted in the roll's time order).</summary>
    private static List<SelectedItem> Items(RollSaveRig rig, int track, params int[] noteNumbers)
    {
        var notes = RollKeyEdits.EditedNotes(rig.Model(track));
        return [.. noteNumbers.Select(number => notes[number].Item)];
    }

    /// <summary>Builds the export, writes it as a file of the rig's folder and gives the bytes.</summary>
    private static byte[] Export(RollSaveRig rig, IReadOnlyList<SelectedItem> selection, RollMidiExportOptions options, RollTimeRange? time = null, int activeTrack = 0)
    {
        var part = RollMidiExport.Build(rig.Score, selection, time, activeTrack, options, out string problem);
        Assert.True(part is not null, problem);
        string path = Path.Combine(rig.FolderPath, "export.mid");
        Assert.Equal("", RollSaveRig.Saver().Save(part!, path));
        return File.ReadAllBytes(path);
    }

    private static List<(long Time, int Value)> WheelOf(byte[] midi) =>
        [.. MidiFile.Read(new MemoryStream(midi)).GetTimedEvents().Where(timed => timed.Event is PitchBendEvent)
            .Select(timed => (timed.Time, (int)((PitchBendEvent)timed.Event).PitchValue))];

    private static List<int> PitchesOf(byte[] midi) => [.. RollSaveRig.MidiNotes(midi).Select(note => note.Pitch).Distinct().Order()];

    // ----- FR-O03: the selection -----

    [Fact]
    public void TheSelectedNotes_AreTheOnlyNotesWritten_AtTheirOwnTimes()
    {
        using var rig = new RollSaveRig(TwoTracks);

        byte[] midi = Export(rig, Items(rig, 0, 1, 2), Options());

        var notes = RollSaveRig.MidiNotes(midi);
        Assert.Equal([(Quarter, 42), (2 * Quarter, 43)], notes.Select(note => (note.Time, note.Pitch)));
    }

    [Fact]
    public void TheOpenSong_IsNotChanged_ByAnExport()
    {
        using var rig = new RollSaveRig(TwoTracks);
        rig.SetValues(1, new NotePerformance(Velocity: 90));
        var before = RollSaveRig.Facts(rig.Model());

        Export(rig, Items(rig, 0, 1), Options(notesOnly: true));

        Assert.Equal(before, RollSaveRig.Facts(rig.Model()));
        Assert.Equal(2, rig.Score.Tracks.Count);
        Assert.False(rig.Screen.History.IsModified);
        Assert.True(RollSaveRig.HasExactValues(rig.Score));
    }

    [Fact]
    public void NothingSelected_IsRefused_WithAPlainSentence()
    {
        using var rig = new RollSaveRig(TwoTracks);

        var part = RollMidiExport.Build(rig.Score, [], null, 0, Options(), out string problem);

        Assert.Null(part);
        Assert.Equal("Select notes first.", problem);
    }

    // ----- FR-O03: exact values and curves are kept (BR-GG4, GG6) -----

    [Fact]
    public void ExactVelocityOffsetLengthAndPitchCurve_AreWrittenAsTheWholeSongWritesThem()
    {
        using var rig = new RollSaveRig(TwoTracks);
        var curve = new PitchWheelPoint[] { new(0, 0), new(240, 1024), new(480, 512) };
        rig.SetValues(1, new NotePerformance(Velocity: 93, OffsetTicks: 30, LengthTicks: 700, PitchWheel: curve));
        Assert.Equal("", rig.Save("whole.mid", out _));
        var wholeNote = RollSaveRig.MidiNotes(File.ReadAllBytes(Path.Combine(rig.FolderPath, "whole.mid"))).First(note => note.Pitch == 42);
        var wholeWheel = WheelOf(File.ReadAllBytes(Path.Combine(rig.FolderPath, "whole.mid"))).Where(point => point.Value != WheelCentre).ToList();

        byte[] midi = Export(rig, Items(rig, 0, 1), Options());

        var note = Assert.Single(RollSaveRig.MidiNotes(midi));
        Assert.Equal(wholeNote, note);
        Assert.Equal((Quarter + 30, 700, 93), (note.Time, note.Length, note.Velocity));
        var wheel = WheelOf(midi);
        Assert.Equal(wholeWheel, wheel.Where(point => point.Value != WheelCentre));
        Assert.Contains((Quarter + 30L + 240, WheelCentre + 1024), wheel);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void OfALegatoSlide_OnlyTheSelectedEndIsWritten_AsAPlainNote(int selected)
    {
        using var rig = new RollSaveRig("\\track \"Lead\" :4 5.3{sl} 7.3 r r |");

        byte[] midi = Export(rig, Items(rig, 0, selected), Options());

        var note = Assert.Single(RollSaveRig.MidiNotes(midi));
        Assert.Equal((selected * Quarter, Quarter), (note.Time, note.Length));
        Assert.All(WheelOf(midi), point => Assert.Equal(WheelCentre, point.Value));
    }

    [Fact]
    public void WithoutTheStartOfALegatoSlideInTheMiddleBar_ItsTargetIsStillInTheFile()
    {
        using var rig = new RollSaveRig("\\track \"Lead\" :1 r | :4 5.3 7.3 9.3{sl} 7.3 | :1 r");
        List<SelectedItem> allButTheStart = [.. new[] { (0, 0), (1, 0), (1, 1), (1, 3), (2, 0) }
            .Select(place => new SelectedItem(new BeatPosition(0, 0, place.Item1, 0, place.Item2), null))];

        byte[] midi = Export(rig, allButTheStart, Options());

        var times = RollSaveRig.MidiNotes(midi).Select(note => note.Time);
        Assert.Equal([4 * Quarter, 5 * Quarter, 7 * Quarter], times);
    }

    [Fact]
    public void ASelectedNoteAfterAGraceNoteOfAnUnselectedBeat_StartsOnTheBeatWithItsFullLength()
    {
        using var rig = new RollSaveRig("\\track \"Lead\" :4 0.6 3.6{gr} 2.6 r r |");

        byte[] midi = Export(rig, [new SelectedItem(new BeatPosition(0, 0, 0, 0, 2), null)], Options());

        var note = Assert.Single(RollSaveRig.MidiNotes(midi));
        Assert.Equal((Quarter, Quarter), (note.Time, note.Length));
    }

    // ----- FR-O03: a time range -----

    [Fact]
    public void ATimeSelection_WritesTheNotesThatStartInsideIt_AndNotTheOnesAtItsEnd()
    {
        using var rig = new RollSaveRig(TwoTracks);

        byte[] midi = Export(rig, [], Options(RollMidiExportRange.TimeSelection), new RollTimeRange(Quarter, 3 * Quarter));

        Assert.Equal([(Quarter, 42), (2 * Quarter, 43)], RollSaveRig.MidiNotes(midi).Select(note => (note.Time, note.Pitch)));
    }

    [Fact]
    public void ATimeSelection_DraggedBackwards_IsTheSameStretch()
    {
        using var rig = new RollSaveRig(TwoTracks);

        byte[] midi = Export(rig, [], Options(RollMidiExportRange.TimeSelection), new RollTimeRange(3 * Quarter, Quarter));

        Assert.Equal([42, 43], PitchesOf(midi));
    }

    [Fact]
    public void ATimeSelection_ReachesIntoLaterBars()
    {
        using var rig = new RollSaveRig(TwoTracks);

        byte[] midi = Export(rig, [], Options(RollMidiExportRange.TimeSelection), new RollTimeRange(3 * Quarter, BarTicks + Quarter));

        Assert.Equal([(3 * Quarter, 40), (BarTicks, 45)], RollSaveRig.MidiNotes(midi).Select(note => (note.Time, note.Pitch)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATimeSelectionThatIsMissingOrEmptyOrHoldsNoNotes_IsRefused(bool hasEmptyOne)
    {
        using var rig = new RollSaveRig(TwoTracks);
        var empty = hasEmptyOne ? new RollTimeRange(Quarter, Quarter) : null;

        var part = RollMidiExport.Build(rig.Score, [], empty, 0, Options(RollMidiExportRange.TimeSelection), out string problem);

        Assert.Null(part);
        Assert.Equal("Select a stretch of time first. Drag along the ruler, or use Time selection starts here and ends here.", problem);
    }

    [Fact]
    public void ATimeSelectionOverRests_IsRefused()
    {
        using var rig = new RollSaveRig(TwoTracks);

        var part = RollMidiExport.Build(rig.Score, [], new RollTimeRange(BarTicks + Quarter, 2 * BarTicks), 0, Options(RollMidiExportRange.TimeSelection), out string problem);

        Assert.Null(part);
        Assert.Equal("There are no notes in the time selection.", problem);
    }

    // ----- FR-O22: which tracks -----

    [Fact]
    public void TheActiveTrack_IsTheDefault_AndWritesOnlyItsNotes()
    {
        using var rig = new RollSaveRig(TwoTracks);
        var selection = Items(rig, 0, 0).Concat(Items(rig, 1, 1)).ToList();

        Assert.Equal(RollMidiExportTracks.ActiveTrack, RollMidiExportTool.OptionsOf(ToolValues.Defaults(RollMidiExportTool.Fields)).Tracks);
        Assert.Equal([LeadStringSixOpen], PitchesOf(Export(rig, selection, Options(), activeTrack: 0)));
        Assert.Equal([BassStringFourOpen], PitchesOf(Export(rig, selection, Options(), activeTrack: 1)));
    }

    [Fact]
    public void TheTracksOfTheSelection_AreAllWritten_ButOnlyTheirSelectedNotes()
    {
        using var rig = new RollSaveRig(TwoTracks);
        var selection = Items(rig, 0, 0).Concat(Items(rig, 1, 1)).ToList();

        byte[] midi = Export(rig, selection, Options(tracks: RollMidiExportTracks.SelectionTracks));

        Assert.Equal([(0, LeadStringSixOpen), (Quarter, BassStringFourOpen)], RollSaveRig.MidiNotes(midi).Select(note => (note.Time, note.Pitch)));
    }

    [Fact]
    public void AllTracks_WriteEveryTracksNotesInTheTimeOfTheSelection()
    {
        using var rig = new RollSaveRig(TwoTracks);

        byte[] midi = Export(rig, Items(rig, 0, 1, 2), Options(tracks: RollMidiExportTracks.AllTracks));

        var played = RollSaveRig.MidiNotes(midi).Select(note => (note.Time, note.Pitch)).ToList();
        Assert.Equal([(Quarter, 42), (Quarter, BassStringFourOpen), (2 * Quarter, 43), (2 * Quarter, BassStringFourOpen)], played.OrderBy(note => note.Time).ThenBy(note => note.Pitch));
    }

    [Fact]
    public void AllTracks_OfOneWholeBarNote_WriteTheOtherTracksNotesOfTheWholeBar()
    {
        using var rig = new RollSaveRig("\\track \"Lead\" :1 0.6 | r | \\track \"Bass\" :4 0.4 0.4 0.4 0.4 | r |");

        byte[] midi = Export(rig, Items(rig, 0, 0), Options(tracks: RollMidiExportTracks.AllTracks));

        var bassTimes = RollSaveRig.MidiNotes(midi).Where(note => note.Pitch == BassStringFourOpen).Select(note => note.Time);
        Assert.Equal([0, Quarter, 2 * Quarter, 3 * Quarter], bassTimes.Order());
    }

    [Fact]
    public void ASelectionOutsideTheActiveTrack_SaysSoAndNamesTheWayOut()
    {
        using var rig = new RollSaveRig(TwoTracks);

        var part = RollMidiExport.Build(rig.Score, Items(rig, 1, 0), null, 0, Options(), out string problem);

        Assert.Null(part);
        Assert.Contains("no notes in the active track", problem);
        Assert.Contains("The tracks of the selection", problem);
    }

    // ----- FR-O10: notes only -----

    [Fact]
    public void NotesOnly_WritesNoBendAtAll_ButTheSameNotes()
    {
        // Bend, vibrato and a pitch curve, then a shift slide, a legato slide, a slide in and a slide out.
        using var rig = new RollSaveRig(":4 3.3{b (0 4)} 5.6{v} 0.6 0.6 | 5.5{ss} 9.5 5.4{sl} 9.4 | 5.3{sib} 5.2{sod} r r |");
        rig.SetValues(2, new NotePerformance(Velocity: 88, PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(480, 2000)]));
        var written = Core.Building.ScoreFacts.AllNotes(rig.Score).Select((note, index) => ((long)index * Quarter, (int)note.RealValue, (long)Quarter)).ToList();
        var all = Items(rig, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        byte[] withBends = Export(rig, all, Options());

        byte[] midi = Export(rig, all, Options(notesOnly: true));

        Assert.Contains(WheelOf(withBends), point => point.Value != WheelCentre);
        Assert.All(WheelOf(midi), point => Assert.Equal(WheelCentre, point.Value));
        Assert.Equal(written, RollSaveRig.MidiNotes(midi).Select(note => ((long)note.Time, (int)note.Pitch, (long)note.Length)));
        Assert.Contains(RollSaveRig.MidiNotes(midi), note => note.Velocity == 88);
    }

    // ----- FR-O23: bends end on the drawn pitch -----

    [Fact]
    public void ADrawnBend_ReachesItsLastDrawnPitchOnTheNoteEnd_AndThenGoesBackToTheCentre()
    {
        using var rig = new RollSaveRig(TwoTracks);
        var drawn = new PitchWheelPoint[] { new(0, 0), new(480, 1024), new(Quarter, 1536) };
        rig.SetValues(1, new NotePerformance(PitchWheel: drawn));

        var wheel = WheelOf(Export(rig, Items(rig, 0, 1), Options()));

        long noteEnd = 2 * Quarter;
        var atEnd = wheel.Where(point => point.Time == noteEnd).Select(point => point.Value).ToList();
        Assert.Equal([WheelCentre + 1536, WheelCentre], atEnd);
        Assert.Contains((Quarter + 480L, WheelCentre + 1024), wheel);
    }

    [Fact]
    public void ADrawnBendThatStopsEarly_HoldsItsLastPitchUpToTheNoteEnd()
    {
        using var rig = new RollSaveRig(TwoTracks);
        rig.SetValues(1, new NotePerformance(PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(240, 2048)]));

        var wheel = WheelOf(Export(rig, Items(rig, 0, 1), Options()));

        // The writer also puts a centre event at the note start; the same value twice is one position of the wheel.
        var inside = wheel.Where(point => point.Time >= Quarter).Distinct().ToList();
        var line = Enumerable.Range(0, 25).Select(step => (Quarter + (10L * step), WheelCentre + (int)Math.Round(2048 * step / 24.0, MidpointRounding.AwayFromZero)));
        Assert.Equal([.. line, (2 * Quarter - 1L, WheelCentre)], inside);
    }

    // ----- FR-O21 and the tool: the window keeps its choices -----

    [Fact]
    public void TheTool_ListsThreeChoices_AndTheTracksChoiceStartsAtTheActiveTrack()
    {
        var tool = EditorTools.Registry.ForId(ExportToolId)!;

        Assert.Equal([RollMidiExportTool.RangeKey, RollMidiExportTool.TracksKey, RollMidiExportTool.NotesOnlyKey], tool.Fields.Select(field => field.Key));
        Assert.Equal("The active track", tool.Fields.First(field => field.Key == RollMidiExportTool.TracksKey).Default);
        Assert.Equal("", EditorKeys.ShortcutOf(EditorAction.ExportSelectionMidi));
    }

    [Fact]
    public void TheLastChoices_ComeBackWhenTheWindowOpensAgain()
    {
        var saved = new Dictionary<string, string>
        {
            [RollMidiExportTool.RangeKey] = RollMidiExportTool.TimeSelectionChoice,
            [RollMidiExportTool.TracksKey] = RollMidiExportTool.AllTracksChoice,
            [RollMidiExportTool.NotesOnlyKey] = ToolField.ToggleText(true),
        };

        var options = RollMidiExportTool.OptionsOf(ToolValues.Merge(RollMidiExportTool.Fields, saved));

        Assert.Equal(new RollMidiExportOptions(RollMidiExportRange.TimeSelection, RollMidiExportTracks.AllTracks, NotesOnly: true), options);
    }

    [Fact]
    public void TheTool_AsksForTheFile_ThenWritesTheChosenNotes_AndSaysSo()
    {
        using var rig = new RollSaveRig(TwoTracks);
        string path = Path.Combine(rig.FolderPath, "picked.mid");
        string? suggested = null;
        rig.Screen.MidiExportTarget = new MidiExportTarget(name =>
        {
            suggested = name;
            return path;
        }, RollSaveRig.Saver());
        rig.Screen.Selection.SelectNotes(RollKeyEdits.EditedNotes(rig.Model()).Skip(1).Take(2).Select(note => NoteOf(rig, note)));

        var result = EditorTools.Registry.ForId(ExportToolId)!.Run(rig.Screen, ToolValues.Defaults(RollMidiExportTool.Fields));

        Assert.True(result.Success, result.Message);
        Assert.Equal($"Saved picked.mid in {Path.GetFileName(rig.FolderPath)}.", result.Message);
        Assert.Equal("T selection.mid", suggested);
        Assert.Equal([42, 43], PitchesOf(File.ReadAllBytes(path)));
        Assert.False(rig.Screen.History.IsModified);
    }

    [Fact]
    public void TheTool_WhenTheMusicianCancelsTheFileWindow_WritesNothing()
    {
        using var rig = new RollSaveRig(TwoTracks);
        rig.Screen.MidiExportTarget = new MidiExportTarget(_ => null, RollSaveRig.Saver());
        rig.Screen.Selection.SelectNotes([NoteOf(rig, RollKeyEdits.EditedNotes(rig.Model())[0])]);

        var result = EditorTools.Registry.ForId(ExportToolId)!.Run(rig.Screen, ToolValues.Defaults(RollMidiExportTool.Fields));

        Assert.True(result.Success);
        Assert.Empty(Directory.GetFiles(rig.FolderPath, "*.mid"));
    }

    [Fact]
    public void TheTool_WithoutATarget_SaysItCannotSave()
    {
        using var rig = new RollSaveRig(TwoTracks);

        var result = EditorTools.Registry.ForId(ExportToolId)!.Run(rig.Screen, ToolValues.Defaults(RollMidiExportTool.Fields));

        Assert.False(result.Success);
        Assert.Equal("This window cannot save a MIDI file.", result.Message);
    }

    // ----- The Demo never saves -----

    [Fact]
    public void TheDemo_RefusesTheExport_BeforeAskingForAFile_AndWritesNothing()
    {
        using var rig = new RollSaveRig(TwoTracks);
        bool asked = false;
        rig.Screen.MidiExportTarget = new MidiExportTarget(_ =>
        {
            asked = true;
            return Path.Combine(rig.FolderPath, "demo.mid");
        }, RollSaveRig.Saver(isDemo: true));
        rig.Screen.Selection.SelectNotes([NoteOf(rig, RollKeyEdits.EditedNotes(rig.Model())[0])]);

        var result = EditorTools.Registry.ForId(ExportToolId)!.Run(rig.Screen, ToolValues.Defaults(RollMidiExportTool.Fields));

        Assert.False(result.Success);
        Assert.StartsWith("The Demo does not save songs.", result.Message);
        Assert.False(asked);
        Assert.Empty(Directory.GetFiles(rig.FolderPath, "*.mid"));
    }

    [Fact]
    public void TheDemoSaver_RefusesAnExportedSong_Too()
    {
        using var rig = new RollSaveRig(TwoTracks);
        var part = RollMidiExport.Build(rig.Score, Items(rig, 0, 1), null, 0, Options(), out _)!;
        string path = Path.Combine(rig.FolderPath, "demo.mid");

        string message = RollSaveRig.Saver(isDemo: true).Save(part, path);

        Assert.StartsWith("The Demo does not save songs.", message);
        Assert.False(File.Exists(path));
    }

    // ----- Every staff and voice (R1-C10-009) -----

    private const string TwoStaves = "\\track \"P\" \\instrument piano \\staff {score} \\tuning piano :4 c4 d4 r r | \\staff {score} \\tuning piano :4 c2 d2 r r |";
    private const string TwoVoices = "\\voice :4 5.2 r r r | \\voice :4 0.6 r r r |";

    [Theory]
    [InlineData(TwoStaves, RollMidiExportRange.TimeSelection, RollMidiExportTracks.ActiveTrack)]
    [InlineData(TwoStaves, RollMidiExportRange.TimeSelection, RollMidiExportTracks.AllTracks)]
    [InlineData(TwoStaves, RollMidiExportRange.SelectedNotes, RollMidiExportTracks.AllTracks)]
    [InlineData(TwoVoices, RollMidiExportRange.TimeSelection, RollMidiExportTracks.ActiveTrack)]
    [InlineData(TwoVoices, RollMidiExportRange.TimeSelection, RollMidiExportTracks.AllTracks)]
    [InlineData(TwoVoices, RollMidiExportRange.SelectedNotes, RollMidiExportTracks.AllTracks)]
    public void ATimeOfTheSong_HoldsTheNotesOfEveryStaffAndVoice(string song, RollMidiExportRange range, RollMidiExportTracks tracks)
    {
        using var rig = new RollSaveRig(song);
        var written = Core.Building.ScoreFacts.AllNotes(rig.Score).Select(note => (int)note.RealValue).Order().ToList();

        var upperNotes = RollKeyEdits.EditedNotes(rig.Model()).Select(note => note.Item).ToList();

        byte[] midi = Export(rig, upperNotes, Options(range, tracks), new RollTimeRange(0, BarTicks));

        Assert.Equal(written, RollSaveRig.MidiNotes(midi).Select(note => note.Pitch).Order());
    }

    // ----- A held note is one sound (R4-E17-001) -----

    [Theory]
    [InlineData(RollMidiExportRange.SelectedNotes, RollMidiExportTracks.ActiveTrack)]
    [InlineData(RollMidiExportRange.TimeSelection, RollMidiExportTracks.ActiveTrack)]
    [InlineData(RollMidiExportRange.SelectedNotes, RollMidiExportTracks.AllTracks)]
    public void ANoteHeldOverABarLine_IsOneNoteOfItsFullLength(RollMidiExportRange range, RollMidiExportTracks tracks)
    {
        using var rig = new RollSaveRig(":4 r r r 0.6 | -.6 r r r |");

        byte[] midi = Export(rig, Items(rig, 0, 0), Options(range, tracks), new RollTimeRange(0, BarTicks));

        var note = Assert.Single(RollSaveRig.MidiNotes(midi));
        Assert.Equal((3L * Quarter, LeadStringSixOpen, 2L * Quarter), (note.Time, note.Pitch, note.Length));
    }

    [Fact]
    public void ATieInsideTheFirstKeptBar_IsNotRefused()
    {
        using var rig = new RollSaveRig(":4 r r r r | 0.6 -.6 r r |");

        byte[] midi = Export(rig, Items(rig, 0, 0), Options());

        var note = Assert.Single(RollSaveRig.MidiNotes(midi));
        Assert.Equal((LeadStringSixOpen, 2L * Quarter), (note.Pitch, note.Length));
    }

    private static AlphaTab.Model.Note NoteOf(RollSaveRig rig, RollNote note)
    {
        var position = note.Position;
        var beat = rig.Score.Tracks[position.Track].Staves[position.Staff].Bars[position.Bar].Voices[position.Voice].Beats[position.Beat];
        return beat.Notes.First(candidate => (int)candidate.String == note.NoteKey);
    }

    [Fact]
    public void AnExportOfLaterBars_PlaysTheSoundThatWasSetBeforeThem()
    {
        using var rig = new RollSaveRig("\\track \"Lead\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 7.6 r r r |");
        Assert.True(rig.Screen.Apply(new SetSoundChangeCommand(0, 1, 30)).Success);
        List<SelectedItem> lastBar = [new(new BeatPosition(0, 0, 2, 0, 0), null)];

        byte[] midi = Export(rig, lastBar, Options());

        var programs = MidiFile.Read(new MemoryStream(midi)).GetTimedEvents().Where(timed => timed.Event is ProgramChangeEvent)
            .Select(timed => (int)((ProgramChangeEvent)timed.Event).ProgramNumber).ToList();
        Assert.Contains(30, programs);
    }

    // ----- A drive without a Recycle Bin -----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheTool_OnADriveWithoutABin_AsksThatTheOldFileIsGone_AndReplacesItOnlyOnYes(bool isAgreed)
    {
        using var rig = new RollSaveRig(TwoTracks);
        string path = Path.Combine(rig.FolderPath, "old.mid");
        File.WriteAllText(path, "old");
        string? question = null;
        rig.Screen.MidiExportTarget = new MidiExportTarget(_ => path, new SongSaver(_ => "", _ => false), asked =>
        {
            question = asked;
            return isAgreed;
        });
        rig.Screen.Selection.SelectNotes([NoteOf(rig, RollKeyEdits.EditedNotes(rig.Model())[0])]);

        var result = EditorTools.Registry.ForId(ExportToolId)!.Run(rig.Screen, ToolValues.Defaults(RollMidiExportTool.Fields));

        Assert.True(result.Success, result.Message);
        Assert.Contains("deleted for good", question);
        Assert.Equal(isAgreed, File.ReadAllBytes(path).Length > "old".Length);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void TheTool_WithABinOrANewFile_AsksNothingMore(bool hasBin, bool isThereAlready)
    {
        using var rig = new RollSaveRig(TwoTracks);
        string path = Path.Combine(rig.FolderPath, "picked.mid");
        if (isThereAlready)
        {
            File.WriteAllText(path, "old");
        }

        int asked = 0;
        rig.Screen.MidiExportTarget = new MidiExportTarget(_ => path, new SongSaver(_ => "", _ => hasBin), _ =>
        {
            asked++;
            return false;
        });
        rig.Screen.Selection.SelectNotes([NoteOf(rig, RollKeyEdits.EditedNotes(rig.Model())[0])]);

        var result = EditorTools.Registry.ForId(ExportToolId)!.Run(rig.Screen, ToolValues.Defaults(RollMidiExportTool.Fields));

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, asked);
        Assert.True(File.ReadAllBytes(path).Length > "old".Length);
    }

    [Fact]
    public void TheWindow_AsksTheQuestionOfTheExportWithAReplaceButton() =>
        Assert.Contains("question => Dialogs.Ask(question, \"Replace\", removesFiles: true)", AppSource.File("ViewModels", "EditorViewModel.cs"));

    // ----- The tracks of a time selection (R16-T11-004) -----

    private const string ThreeTracks = "\\track \"A\" :4 0.6 2.6 r r | \\track \"B\" :4 0.5 r r r | \\track \"C\" :4 0.4 r r r |";

    [Fact]
    public void ATimeSelection_OfTheTracksOfTheSelection_WritesAllNotesOfTheTracksWithASelectedNote()
    {
        using var rig = new RollSaveRig(ThreeTracks);
        var selection = Items(rig, 0, 0).Concat(Items(rig, 1, 0)).ToList();

        byte[] midi = Export(rig, selection, Options(RollMidiExportRange.TimeSelection, RollMidiExportTracks.SelectionTracks), new RollTimeRange(0, BarTicks));

        Assert.Equal([40, 42, 45], PitchesOf(midi));
    }

    [Fact]
    public void ATimeSelection_OfTheTracksOfTheSelection_WithNothingSelected_IsRefused()
    {
        using var rig = new RollSaveRig(ThreeTracks);
        var options = Options(RollMidiExportRange.TimeSelection, RollMidiExportTracks.SelectionTracks);

        var part = RollMidiExport.Build(rig.Score, [], new RollTimeRange(0, BarTicks), 0, options, out string problem);

        Assert.Null(part);
        Assert.Equal("No notes are selected. Choose \"The active track\" or \"All tracks\".", problem);
    }

    // ----- The whole bars of the stretch (R15-VU07-001) -----

    private const string SilentEnds = "\\track \"Lead\" :1 r | :4 0.6 r r r | :4 2.6 r r r | :1 r | :1 r "
        + "\\track \"Bass\" :4 0.4 r r r | :4 r r r r | :1 r | :1 r | :1 r";

    /// <summary>The tick of the last end mark of the file.</summary>
    private static long EndOf(byte[] midi)
    {
        var settings = new ReadingSettings { EndOfTrackStoringPolicy = EndOfTrackStoringPolicy.Store };
        return MidiFile.Read(new MemoryStream(midi), settings).GetTimedEvents().Max(timed => timed.Time);
    }

    [Theory]
    [InlineData(0, 4, "3840:40 7680:42", 4)]
    [InlineData(0, 3, "3840:40 7680:42", 3)]
    [InlineData(2, 40, "0:42", 3)]
    [InlineData(1, 2, "0:40", 1)]
    public void ATimeSelection_HoldsTheWholeBarsOfTheStretch_SilentOnesToo(int fromBar, int toBar, string notes, int bars)
    {
        using var rig = new RollSaveRig(SilentEnds);
        var stretch = new RollTimeRange(fromBar * (long)BarTicks, toBar * (long)BarTicks);

        byte[] midi = Export(rig, [], Options(RollMidiExportRange.TimeSelection), stretch);

        Assert.Equal(notes, string.Join(" ", RollSaveRig.MidiNotes(midi).Select(note => FormattableString.Invariant($"{note.Time}:{note.Pitch}"))));
        Assert.Equal(bars * (long)BarTicks, EndOf(midi));
    }

    [Fact]
    public void TwoTracks_ExportedOverTheSameStretch_HaveTheSameLength()
    {
        using var rig = new RollSaveRig(SilentEnds);
        var stretch = new RollTimeRange(0, 4 * BarTicks);

        byte[] lead = Export(rig, [], Options(RollMidiExportRange.TimeSelection), stretch);
        byte[] bass = Export(rig, [], Options(RollMidiExportRange.TimeSelection), stretch, activeTrack: 1);

        Assert.Equal(EndOf(lead), EndOf(bass));
    }

    [Fact]
    public void TheSelectedNotes_StillGiveOnlyTheirOwnBars()
    {
        using var rig = new RollSaveRig(SilentEnds);

        byte[] midi = Export(rig, Items(rig, 0, 0, 1), Options());

        Assert.Equal(2L * BarTicks, EndOf(midi));
    }

    [Fact]
    public void ABarWithThePercentSignAtTheStartOfTheStretch_PlaysTheBarItRepeats()
    {
        using var rig = new RollSaveRig(":4 3.6 r r r | r r r r | 5.6 r r r |");
        rig.Score.Tracks[0].Staves[0].Bars[1].SimileMark = AlphaTab.Model.SimileMark.Simple;

        byte[] midi = Export(rig, [], Options(RollMidiExportRange.TimeSelection), new RollTimeRange(BarTicks, 3 * BarTicks));

        Assert.Equal([(0L, 43), (BarTicks, 45)], RollSaveRig.MidiNotes(midi).Select(note => ((long)note.Time, (int)note.Pitch)));
    }

    [Fact]
    public void TheTool_TellsWhichFileItWrote_AndNothingWhenTheFileWindowIsCancelled()
    {
        using var rig = new RollSaveRig(TwoTracks);
        string path = Path.Combine(rig.FolderPath, "told.mid");
        var written = new List<string>();
        rig.Screen.Selection.SelectNotes([NoteOf(rig, RollKeyEdits.EditedNotes(rig.Model())[0])]);
        var values = ToolValues.Defaults(RollMidiExportTool.Fields);

        rig.Screen.MidiExportTarget = new MidiExportTarget(_ => null, RollSaveRig.Saver(), Written: written.Add);
        EditorTools.Registry.ForId(ExportToolId)!.Run(rig.Screen, values);
        rig.Screen.MidiExportTarget = new MidiExportTarget(_ => path, RollSaveRig.Saver(), Written: written.Add);
        EditorTools.Registry.ForId(ExportToolId)!.Run(rig.Screen, values);

        Assert.Equal([path], written);
    }

    [Fact]
    public void TheTool_SuggestsTheNameOfTheOpenFile()
    {
        using var rig = new RollSaveRig(TwoTracks);
        string path = Path.Combine(rig.FolderPath, "picked.mid");
        string? suggested = null;
        rig.Screen.SongPath = () => Path.Combine(rig.FolderPath, "Lesson 3.gp5");
        rig.Screen.MidiExportTarget = new MidiExportTarget(name =>
        {
            suggested = name;
            return path;
        }, RollSaveRig.Saver());
        rig.Screen.Selection.SelectNotes(RollKeyEdits.EditedNotes(rig.Model()).Take(1).Select(note => NoteOf(rig, note)));

        var result = EditorTools.Registry.ForId(ExportToolId)!.Run(rig.Screen, ToolValues.Defaults(RollMidiExportTool.Fields));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Lesson 3 selection.mid", suggested);
    }
}
