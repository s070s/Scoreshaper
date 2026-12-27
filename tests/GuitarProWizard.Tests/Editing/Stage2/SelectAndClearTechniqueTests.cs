using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Select by criteria with a technique, and Clear techniques: each mark works over bars and tracks, and a clear is one undo step that leaves texts and lyrics alone.</summary>
public class SelectAndClearTechniqueTests
{
    private const string Plain = "3.6 3.6 3.6 3.6";

    /// <summary>Each technique, a first bar and a second bar that carry it in different places, and how many notes of a bar the filter finds (a hammer-on marks both notes of its pair).</summary>
    public static TheoryData<NoteTechnique, string, string, int> Marks => new()
    {
        { NoteTechnique.HammerOnOrPullOff, "5.6{h} 7.6 3.6 3.6", "3.6 3.6 5.6{h} 7.6", 2 },
        { NoteTechnique.Slide, "5.6{ss} 7.6 3.6 3.6", "3.6 3.6 5.6{ss} 7.6", 1 },
        { NoteTechnique.Bend, "3.6{b (0 4)} 3.6 3.6 3.6", "3.6 3.6 3.6{b (0 4)} 3.6", 1 },
        { NoteTechnique.Vibrato, "3.6{v} 3.6 3.6 3.6", "3.6 3.6 3.6{v} 3.6", 1 },
        { NoteTechnique.PalmMute, "3.6{pm} 3.6 3.6 3.6", "3.6 3.6 3.6{pm} 3.6", 1 },
        { NoteTechnique.LetRing, "3.6{lr} 3.6 3.6 3.6", "3.6 3.6 3.6{lr} 3.6", 1 },
        { NoteTechnique.Staccato, "3.6{st} 3.6 3.6 3.6", "3.6 3.6 3.6{st} 3.6", 1 },
        { NoteTechnique.Accent, "3.6{ac} 3.6 3.6 3.6", "3.6 3.6 3.6{ac} 3.6", 1 },
        { NoteTechnique.Ghost, "3.6{g} 3.6 3.6 3.6", "3.6 3.6 3.6{g} 3.6", 1 },
        { NoteTechnique.Harmonic, "3.6{nh} 3.6 3.6 3.6", "3.6 3.6 3.6{nh} 3.6", 1 },
    };

    private static EditorScreen Open(string firstBar, string secondBar) =>
        new(new EditorSong(TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"A\" :4 {firstBar} | {secondBar} | \\track \"B\" :4 {firstBar} | {secondBar} |"), "", SongPlace.New, [], []));

    private static int MarkedNotes(Score score, NoteTechnique technique) =>
        ScoreFacts.AllNotes(score).Count(note => (NoteFilter.TechniquesOf(note) & technique) != NoteTechnique.None);

    [Theory]
    [MemberData(nameof(Marks))]
    // Clear techniques leaves dead notes, so this row is for the selection only.
    [InlineData(NoteTechnique.Dead, "x.6 3.6 3.6 3.6", "3.6 3.6 x.6 3.6", 1)]
    public void SelectByTechnique_FindsExactlyTheMarkedNotes_OfOneTrack_AndOfASelectedBarOnEveryTrack(NoteTechnique technique, string firstBar, string secondBar, int perBar)
    {
        var screen = Open(firstBar, secondBar);
        var criteria = new SelectByCriteria { Technique = technique };

        var inTrackTwo = SelectBy.Find(screen.Score, screen.Selection, 1, criteria, PitchSelectScope.ActiveTrack);

        Assert.Equal(2 * perBar, inTrackTwo.Count);
        Assert.All(inTrackTwo, item => Assert.Equal(1, item.Position.Track));
        Assert.Equal([0, 1], inTrackTwo.Select(item => item.Position.Bar).Distinct());

        screen.Selection.SelectBars(screen.Score, 0, 1, 1, 1);
        var inSecondBar = SelectBy.Find(screen.Score, screen.Selection, 0, criteria, PitchSelectScope.Selection);

        Assert.Equal(2 * perBar, inSecondBar.Count);
        Assert.All(inSecondBar, item => Assert.Equal(1, item.Position.Bar));
        Assert.Equal([0, 1], inSecondBar.Select(item => item.Position.Track).Distinct());
    }

    [Theory]
    [MemberData(nameof(Marks))]
    public void ClearTechniques_TakesTheMarkOffEveryBarAndTrack_AsOneUndoStep(NoteTechnique technique, string firstBar, string secondBar, int perBar)
    {
        var screen = Open(firstBar, secondBar);
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 1);
        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.Equal(4 * perBar, MarkedNotes(screen.Score, technique));

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, MarkedNotes(screen.Score, technique));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("Undo Clear techniques", screen.History.UndoText);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(4 * perBar, MarkedNotes(screen.Score, technique));
    }

    [Fact]
    public void ClearTechniques_OnlyTouchesTheSelection_AndLeavesTextsAndLyricsAlone()
    {
        var screen = Open("3.6{pm} 3.6{g} 3.6 3.6", "3.6{ac} 3.6 3.6 3.6");
        var firstBeat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        firstBeat.Text = "riff";
        firstBeat.Lyrics = ["la"];
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        var firstBar = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(0, firstBar.Count(beat => beat.Notes.Any(note => NoteFilter.TechniquesOf(note) != NoteTechnique.None)));
        Assert.Equal("riff", firstBar[0].Text);
        Assert.Equal(["la"], firstBar[0].Lyrics);
        Assert.Equal(AccentuationType.Normal, screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].Accentuated);
        // Track B has the same bars and was not selected: its palm mute and accent stay, and so does the accent of bar 2 of track A.
        Assert.Equal(3, MarkedNotes(screen.Score, NoteTechnique.PalmMute | NoteTechnique.Accent));
    }

    [Fact]
    public void ClearTechniques_KeepsABeatsLetRingOnTheNotesThatWereNotSelected()
    {
        var screen = Open("(3.6 4.5) 3.6 3.6 3.6", Plain);
        var chord = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        chord.Notes[0].IsLetRing = true;
        chord.Notes[1].IsLetRing = true;
        screen.Selection.SelectNote(chord.Notes[0]);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal([false, true], chord.Notes.Select(note => note.IsLetRing));
    }

    [Fact]
    public void ClearTechniques_WithNothingToClear_SaysSo_AndChangesNothing()
    {
        var screen = Open(Plain, Plain);
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 1);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.False(result.Success);
        Assert.Equal("The selected notes have no technique marks.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    private const string DeadNotesStaySentence = "Dead notes (x) stay as they are. Use Dead note in the Note menu to change them.";

    [Fact]
    public void ClearTechniques_TakesThePalmMuteOffADeadNote_AndTheBendOffItsNeighbour_ButKeepsTheX()
    {
        var screen = Open("x.6{pm} 3.6{b (0 4)} 3.6 3.6", Plain);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.True(beats[0].Notes[0].IsDead);
        Assert.False(beats[0].Notes[0].IsPalmMute);
        Assert.False(beats[1].Notes[0].HasBend);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ClearTechniques_WithOnlyDeadNotesAsMarks_SaysTheyStay_AndAddsNoUndoStep()
    {
        var screen = Open("x.6 3.6 x.6 3.6", Plain);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.False(result.Success);
        Assert.Equal(DeadNotesStaySentence, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        // Two x in the bar of each of the two tracks.
        Assert.Equal(4, MarkedNotes(screen.Score, NoteTechnique.Dead));
    }

    [Fact]
    public void ClearTechniques_OnADrumTrack_TakesTheAccentOff_AndKeepsTheHit()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 36{ac} 36 36 36 |");
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectBars(score, 0, 0, 0, 0);
        var hit = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        var sound = hit.RealValue;

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal(AccentuationType.None, hit.Accentuated);
        Assert.Equal(sound, hit.RealValue);
        Assert.False(hit.IsDead);
    }

    [Fact]
    public void ClearTechniques_IsAToolWithALineInTheEditMenu()
    {
        var tool = EditorTools.Registry.ForId("clear-techniques");

        Assert.NotNull(tool);
        Assert.Equal(EditorAction.ClearTechniques, tool.Action);
        var edit = EditorMenuBar.Menus.First(menu => menu.Title == "Edit");
        Assert.Contains(edit.Lines, line => line.Action == EditorAction.ClearTechniques && line.Label == "Clear techniques");
    }

    private static readonly Dictionary<string, (Action<Note> Set, Func<Note, bool> Has)> SingleMarks = new()
    {
        ["hammer-on"] = (note => note.IsHammerPullOrigin = true, note => note.IsHammerPullOrigin),
        ["slide in"] = (note => note.SlideInType = SlideInType.IntoFromBelow, note => note.SlideInType != SlideInType.None),
        ["slide out"] = (note => note.SlideOutType = SlideOutType.OutUp, note => note.SlideOutType != SlideOutType.None),
        ["bend"] = (AddBend, note => note.BendType != BendType.None),
        ["vibrato"] = (note => note.Vibrato = VibratoType.Slight, note => note.Vibrato != VibratoType.None),
        ["beat vibrato"] = (note => note.Beat.Vibrato = VibratoType.Slight, note => note.Beat.Vibrato != VibratoType.None),
        ["whammy bar"] = (AddWhammy, note => note.Beat.WhammyBarType != WhammyType.None),
        ["tapping"] = (note => note.Beat.Tap = true, note => note.Beat.Tap),
        ["slap"] = (note => note.Beat.Slap = true, note => note.Beat.Slap),
        ["pop"] = (note => note.Beat.Pop = true, note => note.Beat.Pop),
        ["tremolo picking"] = (note => note.Beat.TremoloPicking = new TremoloPickingEffect { Marks = 2 }, note => note.Beat.TremoloPicking is not null),
        ["pick stroke"] = (note => note.Beat.PickStroke = PickStroke.Down, note => note.Beat.PickStroke != PickStroke.None),
        ["strum"] = (note => note.Beat.BrushType = BrushType.BrushDown, note => note.Beat.BrushType != BrushType.None),
        ["golpe"] = (note => note.Beat.Golpe = GolpeType.Thumb, note => note.Beat.Golpe != GolpeType.None),
        ["rasgueado"] = (note => note.Beat.Rasgueado = Rasgueado.Ii, note => note.Beat.Rasgueado != Rasgueado.None),
        ["palm mute"] = (note => note.IsPalmMute = true, note => note.IsPalmMute),
        ["let ring"] = (note => note.IsLetRing = true, note => note.IsLetRing),
        ["ghost"] = (note => note.IsGhost = true, note => note.IsGhost),
        ["harmonic"] = (note => (note.HarmonicType, note.HarmonicValue) = (HarmonicType.Natural, 3), note => note.HarmonicType != HarmonicType.None),
        ["wah-wah"] = (note => note.Beat.WahPedal = WahPedal.Open, note => note.Beat.WahPedal != WahPedal.None),
        ["accent"] = (note => note.Accentuated = AccentuationType.Normal, note => note.Accentuated != AccentuationType.None),
        ["heavy accent"] = (note => note.Accentuated = AccentuationType.Heavy, note => note.Accentuated != AccentuationType.None),
        ["staccato"] = (note => note.IsStaccato = true, note => note.IsStaccato),
        ["tenuto"] = (note => note.Accentuated = AccentuationType.Tenuto, note => note.Accentuated != AccentuationType.None),
        ["trill"] = (note => (note.TrillValue, note.TrillSpeed) = (note.RealValue + 2, Duration.Sixteenth), note => note.IsTrill),
        ["left-hand tap"] = (note => note.IsLeftHandTapped = true, note => note.IsLeftHandTapped),
        ["fade"] = (note => note.Beat.Fade = FadeType.FadeIn, note => note.Beat.Fade != FadeType.None),
        ["ornament"] = (note => note.Ornament = NoteOrnament.Turn, note => note.Ornament != NoteOrnament.None),
    };

    // Finishing a bar drops a bend or a whammy bar without points.
    private static void AddBend(Note note)
    {
        note.BendType = BendType.Custom;
        note.AddBendPoint(new BendPoint(0, 0));
        note.AddBendPoint(new BendPoint(60, 4));
    }

    private static void AddWhammy(Note note)
    {
        note.Beat.WhammyBarType = WhammyType.Custom;
        note.Beat.AddWhammyBarPoint(new BendPoint(0, 0));
        note.Beat.AddWhammyBarPoint(new BendPoint(60, -4));
    }

    public static TheoryData<string> SingleMarkNames => [.. SingleMarks.Keys];

    private static Note FirstNote(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    [Theory]
    [MemberData(nameof(SingleMarkNames))]
    public void ClearTechniques_TakesEveryMarkOfANoteAndItsBeatOff_AndUndoBringsItBack(string mark)
    {
        var (set, has) = SingleMarks[mark];
        var screen = Open(Plain, Plain);
        set(FirstNote(screen.Score));
        BarRules.Finish([screen.Score.Tracks[0].Staves[0].Bars[0]]);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.False(has(FirstNote(screen.Score)));
        Assert.True(screen.Undo().Success);
        Assert.True(has(FirstNote(screen.Score)));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ClearTechniques_LeavesTheMarksOfAWholeBeat_WhenOnlyOneNoteOfTheChordIsSelected()
    {
        var screen = Open("(3.6{pm} 5.5) 3.6 3.6 3.6", Plain);
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        beat.Tap = true;
        screen.Selection.SelectNote(beat.Notes[0]);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.False(beat.Notes[0].IsPalmMute);
        Assert.True(beat.Tap);
    }

    private const string WhammySentence = "The whammy bar belongs to the whole chord: select all its notes to take it off.";

    private static Beat FirstChord(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

    /// <summary>When the note of this pitch starts and ends in the MIDI file, and how loud.</summary>
    private static List<(long Time, long Length, int Velocity)> Sounds(Score score, int pitch) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Where(note => (int)note.NoteNumber == pitch)
            .Select(note => (note.Time, note.Length, (int)note.Velocity))];

    [Fact]
    public void ClearTechniques_OnOneNoteOfAChord_LeavesTheChordsVibratoOnTheOtherNote()
    {
        var screen = Open("(3.6 5.5) 3.6 3.6 3.6", Plain);
        var chord = FirstChord(screen);
        chord.Vibrato = VibratoType.Slight;
        BarRules.Finish([chord.Voice.Bar]);
        var other = chord.Notes[1];
        int otherPitch = (int)other.RealValue;
        var soundsBefore = Sounds(screen.Score, otherPitch);
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectNote(chord.Notes[0]);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal(VibratoType.None, chord.Vibrato);
        Assert.Equal([VibratoType.None, VibratoType.Slight], chord.Notes.Select(note => note.Vibrato));
        Assert.Equal(soundsBefore, Sounds(screen.Score, otherPitch));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ClearTechniques_OnOneNoteOfAChord_LeavesTheWhammyBarAndSaysSo()
    {
        var screen = Open("(3.6{pm} 5.5) 3.6 3.6 3.6", Plain);
        var chord = FirstChord(screen);
        AddWhammy(chord.Notes[0]);
        BarRules.Finish([chord.Voice.Bar]);
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectNote(chord.Notes[0]);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal(WhammySentence, result.Message);
        Assert.False(chord.Notes[0].IsPalmMute);
        Assert.True(chord.HasWhammyBar);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ClearTechniques_WithOnlyAWhammyBar_IsRefusedForOneNote_AndTakesItOffForBoth()
    {
        var screen = Open("(3.6 5.5) 3.6 3.6 3.6", Plain);
        var chord = FirstChord(screen);
        AddWhammy(chord.Notes[0]);
        BarRules.Finish([chord.Voice.Bar]);
        screen.Selection.SelectNote(chord.Notes[0]);

        var refused = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.False(refused.Success);
        Assert.Equal(WhammySentence, refused.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.True(chord.HasWhammyBar);

        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.False(chord.HasWhammyBar);
    }

    [Fact]
    public void ClearTechniques_KeepsLoudnessSlursFermatasAndFingerings()
    {
        var screen = Open("3.6{pm} 3.6 3.6 3.6", Plain);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        beats[0].Dynamics = DynamicValue.PP;
        beats[0].Crescendo = CrescendoType.Crescendo;
        beats[0].Fermata = new Fermata { Type = FermataType.Medium, Length = 1 };
        beats[0].Notes[0].LeftHandFinger = Fingers.IndexFinger;
        beats[0].Notes[0].ShowStringNumber = true;
        beats[0].Notes[0].IsSlurDestination = true;
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        var note = beats[0].Notes[0];
        Assert.False(note.IsPalmMute);
        Assert.Equal((DynamicValue.PP, CrescendoType.Crescendo), (beats[0].Dynamics, beats[0].Crescendo));
        Assert.Equal(FermataType.Medium, beats[0].Fermata!.Type);
        Assert.Equal((Fingers.IndexFinger, true, true), (note.LeftHandFinger, note.ShowStringNumber, note.IsSlurDestination));
    }
}
