using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Editing;

public class EditorSidePanelTests
{
    // Capo 2 on a guitar; 3/4 in D major with a repeat start in bar 1 and its end in bar 2; 4/4 in C from bar 3. The first note is fret 3 on the lowest string.
    private const string Song =
        "\\title \"Panel\" . \\tempo 100 \\track \"Guitar\" \\instrument 25 \\capo 2 \\ts 3 4 \\ks D \\ro :4 3.6 0.5 2.4 | \\rc 2 :4 3.6 0.5 2.4 | \\ts 4 4 \\ks C :4 3.6 0.5 2.4 5.3 | :4 3.6 0.5 2.4 5.3 |";

    private static (EditorScreen Screen, EditorSidePanel Panel) Open(string alphaTex = Song)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return (screen, new EditorSidePanel(screen, new EditorToolbar(screen)));
    }

    [Fact]
    public void Values_ShowTheNoteTheTrackAndTheBarUnderTheCursor()
    {
        var (_, panel) = Open();

        var shown = Enum.GetValues<PanelField>().ToDictionary(field => field, panel.Value);

        Assert.Equal(("6", "3", "A", "2", "1/4"), (shown[PanelField.String], shown[PanelField.Fret], shown[PanelField.Pitch], shown[PanelField.Octave], shown[PanelField.Length]));
        Assert.Equal(("Guitar", "Acoustic guitar (steel)", "Standard", "2"), (shown[PanelField.TrackName], shown[PanelField.Instrument], shown[PanelField.Tuning], shown[PanelField.Capo]));
        Assert.Equal(("3/4", "D", "Major", "Starts here", "100"), (shown[PanelField.TimeSignature], shown[PanelField.Key], shown[PanelField.KeyQuality], shown[PanelField.Repeat], shown[PanelField.Tempo]));
        Assert.Equal("Bar 1 of 4", panel.BarText);
    }

    [Fact]
    public void Technique_ListsEveryMark_ShowsTheOnesOfTheNote_AndAChangeIsOneUndoStep()
    {
        var (screen, panel) = Open();

        Assert.Equal(
            ["Palm mute", "Let ring", "Dead note", "Ghost note", "Hammer-on or pull-off", "Slide", "Bend", "Vibrato", "Whammy bar", "Harmonic", "Trill",
                "Tremolo picking", "Tapping", "Slap", "Pop", "Pick stroke", "Strum", "Wah-wah", "Golpe", "Rasgueado"],
            panel.TechniqueMarks().Select(mark => mark.Name));
        Assert.Equal("None", panel.TechniqueSummary());

        Assert.True(panel.ToggleTechnique("Palm mute").Success);
        Assert.True(panel.ToggleTechnique("Ghost note").Success);

        Assert.Equal("Palm mute, Ghost note", panel.TechniqueSummary());
        Assert.Equal(2, screen.History.UndoSteps);
        Assert.Equal("Undo Add ghost note", screen.History.UndoText);
        Assert.True(panel.ToggleTechnique("Palm mute").Success);
        Assert.Equal("Ghost note", panel.TechniqueSummary());
        Assert.True(screen.Undo().Success);
        Assert.Equal("Palm mute, Ghost note", panel.TechniqueSummary());
    }

    [Fact]
    public void Technique_WithNoNoteUnderTheCursor_SaysSo()
    {
        var (_, panel) = Open("\\title \"Panel\" . \\track \"Guitar\" :4 r 3.6 |");

        var result = panel.ToggleTechnique("Let ring");

        Assert.False(result.Success);
        Assert.Equal("Place the cursor on a note first.", result.Message);
        Assert.Equal("None", panel.TechniqueSummary());
    }

    [Fact]
    public void Key_IsShownAsItsRootAndMajorOrMinor()
    {
        var (screen, panel) = Open();

        panel.StepBar(2);

        Assert.Equal(("C", "Major"), (panel.Value(PanelField.Key), panel.Value(PanelField.KeyQuality)));
        Assert.Contains("F#", panel.Choices(PanelField.Key));
        Assert.Equal(["Major", "Minor"], panel.Choices(PanelField.KeyQuality));
        Assert.True(panel.Set(PanelField.KeyQuality, "Minor").Success);
        Assert.Equal(("C", "Minor"), (panel.Value(PanelField.Key), panel.Value(PanelField.KeyQuality)));
        Assert.Equal(-3, (int)screen.Score.MasterBars[2].KeySignature);
    }

    [Fact]
    public void PitchAndOctave_ChangeEverySelectedNote_AndFollowTheKeySpelling()
    {
        var (screen, panel) = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.True(panel.Set(PanelField.Octave, "3").Success);

        var pitches = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => (int)beat.Notes[0].RealValue);
        // With the capo on fret 2: A2 B2 F#3 become A3 B3, and F#3 stays.
        Assert.Equal([57, 59, 54], pitches);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Contains("F#", panel.Choices(PanelField.Pitch));
        Assert.Equal(10, panel.Choices(PanelField.Octave).Count);
    }

    [Fact]
    public void Instrument_OfATrackWithNotes_AsksFirst_AndNoChangesNothing()
    {
        var (screen, panel) = Open();
        var questions = new List<string>();

        var result = panel.Set(PanelField.Instrument, "Piano", confirm: question =>
        {
            questions.Add(question);
            return false;
        });

        Assert.True(result.Success);
        Assert.Equal([EditorSidePanel.InstrumentQuestion(screen.Score.Tracks[0].Name, "Piano")], questions);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.True(panel.Set(PanelField.Instrument, "Piano", confirm: _ => true).Success);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void OnAPianoTrack_StringAndFretAreEmpty_AndPitchAndOctaveShowTheNote()
    {
        var (screen, panel) = Open("\\title \"P\" . \\track \"Piano\" \\instrument piano :4 Eb4 r r r |");
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        screen.Cursor.MoveTo(beat, StaffKind.Standard, null, (int)beat.Notes[0].RealValue);

        Assert.Equal(("", "", "D#", "4"), (panel.Value(PanelField.String), panel.Value(PanelField.Fret), panel.Value(PanelField.Pitch), panel.Value(PanelField.Octave)));
        Assert.True(panel.Set(PanelField.Pitch, "F").Success);
        Assert.Equal(65, beat.Notes[0].RealValue);
    }

    [Fact]
    public void Pitch_OnADrumTrack_NamesTheDrum_AndChoosingAnotherChangesTheHit()
    {
        var (screen, panel) = Open("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |");
        var kick = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        screen.Cursor.MoveTo(kick, StaffKind.Standard, null, MusicReader.SoundingPitch(kick.Notes[0]));

        Assert.Equal(("Kick", ""), (panel.Value(PanelField.Pitch), panel.Value(PanelField.Octave)));
        Assert.Empty(panel.Choices(PanelField.Octave));
        Assert.True(panel.Set(PanelField.Pitch, "Snare").Success, panel.Value(PanelField.Pitch));

        Assert.Equal("Snare", panel.Value(PanelField.Pitch));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Instrument_OffersAll128GeneralMidiNames_ShortListOnTop_AndShowsTheNameNotANumber()
    {
        var general = MidiFileReader.GeneralMidiInstruments;
        var (_, panel) = Open();

        var choices = panel.Choices(PanelField.Instrument);

        Assert.Equal(128, general.Count);
        Assert.Equal(128, general.Distinct().Count());
        Assert.Equal(NewSongChoices.PitchedInstruments.Select(choice => InstrumentFamilies.SoundName(choice.Program)), choices.Take(NewSongChoices.PitchedInstruments.Count));
        Assert.DoesNotContain("Drums", choices);
        // Every sound is offered once, under the name the track list and the Sound window use.
        var otherNames = InstrumentFamilies.SoundNames.Where((_, program) => NewSongChoices.PitchedInstruments.All(choice => choice.Program != program));
        Assert.Equal(otherNames, choices.Skip(NewSongChoices.PitchedInstruments.Count));
        Assert.Equal((128, 128), (choices.Count, choices.Distinct().Count()));
        foreach (int program in new[] { 0, 25, 27, 33, 48 })
        {
            Assert.Contains(InstrumentFamilies.SoundName(program), choices);
        }

        // A name saved with the older capitals still names its sound.
        Assert.True(panel.Set(PanelField.Instrument, "Overdriven Guitar").Success);
        Assert.Equal("Overdriven guitar", panel.Value(PanelField.Instrument));
    }

    [Theory]
    [InlineData(PanelField.Fret, "5")]
    [InlineData(PanelField.Pitch, "B")]
    [InlineData(PanelField.Octave, "3")]
    [InlineData(PanelField.Length, "1/8")]
    [InlineData(PanelField.Velocity, "100")]
    [InlineData(PanelField.TrackName, "Lead")]
    [InlineData(PanelField.Instrument, "Electric bass (finger)")]
    [InlineData(PanelField.Capo, "None")]
    [InlineData(PanelField.TimeSignature, "4/4")]
    [InlineData(PanelField.Key, "G")]
    [InlineData(PanelField.KeyQuality, "Minor")]
    [InlineData(PanelField.Repeat, "None")]
    [InlineData(PanelField.Tempo, "140")]
    public void ChangedValue_RunsItsCommand_AndUndoRestoresIt(PanelField field, string text)
    {
        var (screen, panel) = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        string oldValue = panel.Value(field);

        var result = panel.Set(field, text);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(text, panel.Value(field));
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(oldValue, panel.Value(field));
    }

    [Fact]
    public void String_MovesTheNoteToTheOtherStringAndKeepsItsSound()
    {
        var (screen, panel) = Open();
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1];
        screen.Cursor.MoveTo(beat, StaffKind.Tab, 2, null);
        int soundBefore = (int)screen.Cursor.MatchingNote!.RealValue;
        Assert.Equal(("5", "0"), (panel.Value(PanelField.String), panel.Value(PanelField.Fret)));

        Assert.True(panel.Set(PanelField.String, "6").Success);

        Assert.Equal(soundBefore, (int)screen.Cursor.MatchingNote!.RealValue);
        Assert.Equal(("6", "5"), (panel.Value(PanelField.String), panel.Value(PanelField.Fret)));
        Assert.True(screen.Undo().Success);
        var undone = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];
        Assert.Equal((2, 0), ((int)undone.String, (int)undone.Fret));
    }

    [Fact]
    public void SameValue_ChangesNothing()
    {
        var (screen, panel) = Open();

        Assert.True(panel.Set(PanelField.Tempo, "100").Success);

        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData(PanelField.Tempo, "fast", "Type a tempo in beats per minute, for example 120 or 92.5.")]
    [InlineData(PanelField.TimeSignature, "three four", "Write a time signature like 3/4 or 6/8.")]
    [InlineData(PanelField.Capo, "13", "The capo goes on fret 1 to 12, or off.")]
    [InlineData(PanelField.Capo, "high", "The capo goes on fret 1 to 12, or None.")]
    [InlineData(PanelField.Fret, "99", "A fret goes from 0 to 22.")]
    [InlineData(PanelField.String, "9", "This track has strings 1 to 6.")]
    [InlineData(PanelField.Velocity, "128", "Velocity goes from 1 (softest) to 127 (loudest).")]
    [InlineData(PanelField.Velocity, "loud", "Velocity goes from 1 (softest) to 127 (loudest).")]
    [InlineData(PanelField.Pitch, "H", "Choose a note name from the list, like C or F#.")]
    [InlineData(PanelField.Octave, "12", "An octave goes from 0 to 9; middle C is C4.")]
    [InlineData(PanelField.Octave, "1", "The note in bar 1 would be below the lowest string.")]
    [InlineData(PanelField.Key, "H", "Choose a key from the lists, like G and major.")]
    [InlineData(PanelField.KeyQuality, "Dorian", "Choose a key from the lists, like G and major.")]
    [InlineData(PanelField.TrackName, "  ", "Give the track a name.")]
    [InlineData(PanelField.Tuning, "Drop D", "The tuning is changed in the tuning window.")]
    public void BadText_IsRefusedInWords_AndTheSongStays(PanelField field, string text, string sentence)
    {
        var (screen, panel) = Open();

        var result = panel.Set(field, text);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Capo_WhenTheSoundCannotBeKept_AsksAndKeepsTheFretsOnYes()
    {
        var (screen, panel) = Open("\\title \"T\" . :4 0.6 0.6 2.5 5.5 |");
        string? asked = null;

        var result = panel.Set(PanelField.Capo, "5", question =>
        {
            asked = question;
            return true;
        }, askCapo: _ => TuningKeep.Sound);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Keep the frets instead?\n\n2 notes cannot keep their sound (bar 1, beat 1; bar 1, beat 2). With Keep the frets every note of this track stays on its fret, also the ones that would fit, so the track sounds different. Undo takes it back.", asked);
        Assert.Equal("5", panel.Value(PanelField.Capo));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Capo_WhenTheQuestionIsAnsweredNo_ChangesNothing()
    {
        var (screen, panel) = Open("\\title \"T\" . :4 0.6 0.6 2.5 5.5 |");

        var result = panel.Set(PanelField.Capo, "5", _ => false, askCapo: _ => TuningKeep.Sound);

        Assert.False(result.Success);
        Assert.Equal("None", panel.Value(PanelField.Capo));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Repeat_StartWithNoEndAfterIt_AddsTheEndInTheSameStep()
    {
        var (screen, panel) = Open();
        panel.StepBar(2);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = panel.Set(PanelField.Repeat, EditorSidePanel.RepeatStart);

        Assert.True(result.Success, result.Message);
        Assert.Equal(EditorSidePanel.RepeatBoth, panel.Value(PanelField.Repeat));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(EditorSidePanel.RepeatNone, panel.Value(PanelField.Repeat));
    }

    [Fact]
    public void Repeat_StartBeforeAnExistingEnd_AddsOnlyTheStart()
    {
        var (screen, panel) = Open("\\title \"T\" . :4 3.6 0.5 2.4 | :4 3.6 0.5 2.4 | \\rc 2 :4 3.6 0.5 2.4 |");

        Assert.True(panel.Set(PanelField.Repeat, EditorSidePanel.RepeatStart).Success);

        Assert.Equal(EditorSidePanel.RepeatStart, panel.Value(PanelField.Repeat));
        Assert.False(screen.Score.MasterBars[0].IsRepeatEnd);
    }

    [Fact]
    public void Tempo_InABarWithoutItsOwnMark_ShowsTheTempoBeforeAndSetsAMarkThere()
    {
        var (screen, panel) = Open();
        panel.StepBar(1);
        Assert.Equal("100", panel.Value(PanelField.Tempo));

        Assert.True(panel.Set(PanelField.Tempo, "90.5").Success);

        Assert.Equal("90.5", panel.Value(PanelField.Tempo));
        Assert.Equal(90.5, screen.Score.MasterBars[1].TempoAutomations[0].Value);
    }

    [Fact]
    public void StepBar_MovesTheCursorAndStopsAtTheFirstAndLastBar()
    {
        var (screen, panel) = Open();
        Assert.False(panel.HasPreviousBar);

        panel.StepBar(-1);
        Assert.Equal(0, screen.Cursor.Bar);

        panel.StepBar(1);
        panel.StepBar(1);
        panel.StepBar(1);
        panel.StepBar(1);

        Assert.Equal(3, screen.Cursor.Bar);
        Assert.Equal("Bar 4 of 4", panel.BarText);
        Assert.False(panel.HasNextBar);
    }

    [Fact]
    public void Bar_AtTheEndOfTheSong_IsTheLastBar()
    {
        var (screen, panel) = Open();
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();

        Assert.True(screen.Cursor.IsAtEnd);
        Assert.Equal(3, panel.Bar);
    }

    [Theory]
    [InlineData(PanelField.Tuning, true)]
    [InlineData(PanelField.Capo, false)]
    [InlineData(PanelField.Tempo, false)]
    public void IsChangedInWindow_IsOnlyTheTuningRow(PanelField field, bool expected) =>
        Assert.Equal(expected, EditorSidePanel.IsChangedInWindow(field));

    [Theory]
    [InlineData(FieldKind.Tempo, PanelField.Tempo)]
    [InlineData(FieldKind.Capo, PanelField.Capo)]
    [InlineData(FieldKind.TimeSignature, PanelField.TimeSignature)]
    [InlineData(FieldKind.KeySignature, PanelField.Key)]
    [InlineData(FieldKind.Tuning, PanelField.Tuning)]
    [InlineData(FieldKind.RepeatStart, PanelField.Repeat)]
    [InlineData(FieldKind.RepeatEnd, PanelField.Repeat)]
    public void Open_NamesTheFieldOfTheMark_AndMovesTheCursorToItsBar(FieldKind kind, PanelField expected)
    {
        var (screen, panel) = Open();
        screen.Selection.SelectBeat(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]);

        var field = panel.Open(new FieldHit(kind, 2), null);

        Assert.Equal(expected, field);
        Assert.Equal(2, screen.Cursor.Bar);
        Assert.True(screen.Selection.IsEmpty);
        Assert.Equal("C", panel.Value(PanelField.Key));
    }

    [Fact]
    public void ChangeTuning_RunsTheChosenTuningAsOneUndoStep_AndCancelChangesNothing()
    {
        var (screen, panel) = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(panel.ChangeTuning(_ => false).Success);
        Assert.Equal(0, screen.History.UndoSteps);

        var result = panel.ChangeTuning(state => state.ChooseNamed("Drop D"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(("Drop D", 1), (panel.Value(PanelField.Tuning), screen.History.UndoSteps));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal("Standard", panel.Value(PanelField.Tuning));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void ChangeTuning_AfterNo_ShowsTheWindowAgainWithTheTypedStrings(bool appliesAgain, int undoSteps)
    {
        var (screen, panel) = Open("\\title \"T\" . :4 0.6 0.5 0.4 0.3 |");
        int shown = 0;
        string lowestAtSecondShow = "";

        var result = panel.ChangeTuning(
            state =>
            {
                shown++;
                if (shown == 1)
                {
                    return state.SetAll(["A2", "D3", "G3", "C4", "E4", "A4"]).Success;
                }

                lowestAtSecondShow = state.NoteName(0);
                return appliesAgain && state.SetAll(["D2", "A2", "D3", "G3", "B3", "E4"]).Success;
            },
            _ => false);

        Assert.True(result.Success, result.Message);
        Assert.Equal((2, "A2", undoSteps), (shown, lowestAtSecondShow, screen.History.UndoSteps));
    }

    [Fact]
    public void ChangeTuning_OnATrackWithoutStrings_SaysSo()
    {
        var (_, panel) = Open("\\title \"P\" . \\track \"Piano\" \\instrument 0 :4 c4 d4 e4 f4 |");

        var result = panel.ChangeTuning(_ => true);

        Assert.Equal("This track has no strings, so it has no tuning.", result.Message);
    }

    [Fact]
    public void FieldAt_FindsEveryMarkOnTheDrawnMusic_AndNoNoteHead()
    {
        var (screen, _) = Open();
        double scale = screen.DrawScale;
        var spot = screen.Placed[0];
        var found = new List<FieldKind>();

        foreach (var field in spot.Line.Fields)
        {
            double x = spot.X + ((field.Box.X + (field.Box.Width / 2)) * scale);
            double y = spot.Y + ((field.Box.Y + (field.Box.Height / 2)) * scale);
            Assert.Equal(new FieldHit(field.Kind, field.Bar), screen.FieldAt(x, y));
            found.Add(field.Kind);
        }

        Assert.Contains(FieldKind.Tempo, found);
        Assert.Contains(FieldKind.TimeSignature, found);
        Assert.Contains(FieldKind.KeySignature, found);
        Assert.Contains(FieldKind.Capo, found);
        Assert.Contains(FieldKind.RepeatStart, found);
        var note = spot.Line.Notes[0].Box;
        Assert.Null(screen.FieldAt(spot.X + ((note.X + (note.Width / 2)) * scale), spot.Y + ((note.Y + (note.Height / 2)) * scale)));
    }

    private const string DrumsWithATom = "\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 (36 48) 38 42 38 |";

    private static (EditorScreen Screen, EditorSidePanel Panel, Beat Beat) OpenOnTheTom()
    {
        var (screen, panel) = Open(DrumsWithATom);
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        screen.Cursor.MoveTo(beat, StaffKind.Standard, null, 48);
        return (screen, panel, beat);
    }

    private static List<int> Sounds(Beat beat) => [.. beat.Notes.Select(MusicReader.SoundingPitch).Order()];

    [Fact]
    public void ADrumOutsideThePieces_IsShownAndChanged_NotTheKickOfTheBeat()
    {
        var (screen, panel, beat) = OpenOnTheTom();
        var staff = screen.Score.Tracks[0].Staves[0];
        var kick = beat.Notes.Single(note => MusicReader.SoundingPitch(note) == 36);
        int kickVelocity = VelocityNotes.Of(kick);

        Assert.Equal(DrumKit.NameOf(staff, 48), panel.Value(PanelField.Pitch));
        Assert.True(panel.Set(PanelField.Velocity, "40").Success);

        Assert.Equal("40", panel.Value(PanelField.Velocity));
        Assert.Equal(kickVelocity, VelocityNotes.Of(beat.Notes.Single(note => MusicReader.SoundingPitch(note) == 36)));
    }

    [Fact]
    public void SetTempo_AfterAClickOnAMarkWhileTheSongPlays_WritesTheBarOfTheMark()
    {
        var bars = string.Join(" | ", Enumerable.Repeat("3.6 3.6 3.6 3.6", 10));
        var (screen, panel) = Open($"\\title \"Ten\" . \\tempo 120 :4 {bars} |");
        using var transport = new EditorTransport(screen);
        transport.Begin();
        using var hold = transport.HoldCursor();

        panel.Open(new FieldHit(FieldKind.Tempo, 2), 0);
        transport.Tick(8 * 2000 + 10);
        Assert.True(panel.Set(PanelField.Tempo, "90").Success);

        Assert.Equal(120, RollPlayLine.TempoAt(screen.Score, 1));
        Assert.Equal(90, RollPlayLine.TempoAt(screen.Score, 2));
    }

    [Fact]
    public void Delete_OnADrumOutsideThePieces_TakesOnlyThatHit()
    {
        var (screen, _, beat) = OpenOnTheTom();

        Assert.True(new EditorKeyActions(screen, new EditorToolbar(screen)).Do(EditorAction.Delete).Success);

        Assert.Equal([36], Sounds(beat));
        Assert.True(screen.Undo().Success);
        Assert.Equal([36, 48], Sounds(beat));
    }

    [Fact]
    public void ChoosingAnotherDrumForTheOnlyHit_KeepsTheRollOfTheBeat()
    {
        var (screen, panel) = Open("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 38 42 38 |");
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        beat.TremoloPicking = new TremoloPickingEffect { Marks = 2 };
        screen.Cursor.MoveTo(beat, StaffKind.Standard, null, 36);

        Assert.True(panel.Set(PanelField.Pitch, "Snare").Success);

        Assert.Equal([38], Sounds(beat));
        Assert.NotNull(beat.TremoloPicking);
    }

    [Fact]
    public void Velocity_OnTheHeldPartOfANote_ShowsAndSetsTheVelocityOfTheNote()
    {
        var (screen, panel) = Open("\\title \"T\" . :1 0.6 | -.6 |");
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        NotePerformances.Set(bars[0].Voices[0].Beats[0].Notes[0], new NotePerformance(Velocity: 40));
        screen.Cursor.GoToBar(1);
        Assert.Equal("40", panel.Value(PanelField.Velocity));

        Assert.True(panel.Set(PanelField.Velocity, "60").Success);

        Assert.Equal("60", panel.Value(PanelField.Velocity));
        Assert.True(screen.Undo().Success);
        Assert.Equal("40", panel.Value(PanelField.Velocity));
    }

    [Theory]
    [InlineData(25, "E4 B3 G3 D3 A2 D2", "0.6", 30)]
    [InlineData(25, "E4 B3 G3 D3 A2 E2 B1", "0.7", 30)]
    [InlineData(33, "G2 D2 A1 E1 B0", "0.5", 34)]
    public void Instrument_OfATrackInALowTuning_TakesAnotherSound_AndUndoBringsTheOldOneBack(int oldProgram, string tuning, string lowNote, int program)
    {
        var (screen, panel) = Open($"\\title \"L\" . \\track \"Low\" \\instrument {oldProgram} \\tuning {tuning} :4 {lowNote} r r r |");
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = panel.Set(PanelField.Instrument, Core.Midi.MidiFileReader.GeneralMidiInstruments[program], confirm: _ => true);

        Assert.True(result.Success, result.Message);
        Assert.Equal(program, (int)screen.Score.Tracks[0].PlaybackInfo.Program);
        Assert.True(screen.Undo().Success);
        Assert.Equal(oldProgram, (int)screen.Score.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    private const string OpenShapes = "\\title \"T\" . :4 0.6 2.5 3.4 0.1 |";

    private static string FretsAndPitches(Score score) => string.Join(" ",
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => $"{note.Fret}:{(int)note.RealValue}"));

    [Fact]
    public void Capo_OnAndOffKeepingTheFrets_GivesTheSongBack_EachOneUndoStep()
    {
        var (screen, panel) = Open(OpenShapes);
        string before = FretsAndPitches(screen.Score);
        var questions = new List<string>();
        TuningKeep? KeepFrets(string question)
        {
            questions.Add(question);
            return TuningKeep.Frets;
        }

        Assert.True(panel.Set(PanelField.Capo, "2", askCapo: KeepFrets).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("0:42 2:49 3:55 0:66", FretsAndPitches(screen.Score));
        Assert.True(panel.Set(PanelField.Capo, "None", askCapo: KeepFrets).Success);

        Assert.Equal(before, FretsAndPitches(screen.Score));
        Assert.Equal(2, screen.History.UndoSteps);
        Assert.Equal(2, questions.Count);
    }

    [Fact]
    public void Capo_KeepingTheSound_MovesTheFretsWithoutAFurtherQuestion()
    {
        var (screen, panel) = Open("\\title \"T\" . :4 3.6 5.5 |");
        string? further = null;

        var result = panel.Set(PanelField.Capo, "2", question =>
        {
            further = question;
            return true;
        }, askCapo: _ => TuningKeep.Sound);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1:43 3:50", FretsAndPitches(screen.Score));
        Assert.Null(further);
    }

    [Fact]
    public void Capo_Cancelled_ChangesNothing()
    {
        var (screen, panel) = Open("\\title \"T\" . :4 3.6 5.5 |"); // notes that could keep their sound: only Cancel stops the change
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = panel.Set(PanelField.Capo, "2", askCapo: _ => null);

        Assert.False(result.Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData("\\title \"T\" . :4 r r |", "2")]
    [InlineData(OpenShapes, "None")]
    public void Capo_OfATrackWithoutNotesOrAValueAlreadySet_AsksNothing(string alphaTex, string capo)
    {
        var (_, panel) = Open(alphaTex);
        int asked = 0;

        var result = panel.Set(PanelField.Capo, capo, askCapo: _ =>
        {
            asked++;
            return null;
        });

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, asked);
    }

    // ----- Plays, and "Starts here" followed by "Ends here" -----

    private const string PlainBar = ":4 3.6 0.5 2.4 | ";
    private const string EightBars = "\\title \"T\" . " + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar;
    private const string RepeatBeforeThem = "\\title \"T\" . \\ro " + PlainBar + "\\rc 2 " + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar;
    private const string RepeatAfterThem = "\\title \"T\" . " + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar + "\\ro " + PlainBar + "\\rc 2 " + PlainBar;

    /// <summary>The repeat signs by bar: "3:S 5:E2" is a start on bar 3 and an end on bar 5 that plays twice.</summary>
    private static string RepeatSigns(Score score) => string.Join(" ", score.MasterBars.SelectMany(masterBar => new[]
    {
        masterBar.IsRepeatStart ? $"{masterBar.Index + 1}:S" : "",
        masterBar.IsRepeatEnd ? $"{masterBar.Index + 1}:E{masterBar.RepeatCount}" : "",
    }).Where(sign => sign.Length > 0));

    private static EditResult ChooseOnBar(EditorScreen screen, EditorSidePanel panel, int bar, string choice)
    {
        screen.Cursor.GoToBar(bar - 1);
        return panel.Set(PanelField.Repeat, choice);
    }

    [Fact]
    public void Plays_ShowsAndSetsTheCountOfTheRepeatThatEndsOnTheBar()
    {
        var (screen, panel) = Open();
        Assert.Equal("", panel.Value(PanelField.RepeatPlays));
        panel.StepBar(1);
        Assert.Equal("2", panel.Value(PanelField.RepeatPlays));

        Assert.True(panel.Set(PanelField.RepeatPlays, "3").Success);

        Assert.Equal("3", panel.Value(PanelField.RepeatPlays));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal("2", panel.Value(PanelField.RepeatPlays));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("100")]
    [InlineData("twice")]
    [InlineData("")]
    public void Plays_TakesOnly2To99(string text)
    {
        var (screen, panel) = Open();
        panel.StepBar(1);

        var result = panel.Set(PanelField.RepeatPlays, text);

        Assert.Equal("A repeat plays 2 to 99 times.", result.Message);
        Assert.Equal("2", panel.Value(PanelField.RepeatPlays));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Plays_OnABarWithoutARepeatEnd_SaysSo()
    {
        var (screen, panel) = Open();

        var result = panel.Set(PanelField.RepeatPlays, "3");

        Assert.Equal("Only a bar with a repeat end has a number of plays.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Plays_ACountAbove99FromTheSong_IsShownAndKept()
    {
        var (screen, panel) = Open();
        screen.Score.MasterBars[1].RepeatCount = 100;
        panel.StepBar(1);

        Assert.True(panel.Set(PanelField.RepeatPlays, "100").Success);

        Assert.Equal("100", panel.Value(PanelField.RepeatPlays));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData(EightBars, "", "")]
    [InlineData(RepeatBeforeThem, "1:S 2:E2 ", "")]
    [InlineData(RepeatAfterThem, "", " 7:S 8:E2")]
    public void Repeat_StartsHereThenEndsHere_MovesTheEndThatStoodIn(string song, string before, string after)
    {
        var (screen, panel) = Open(song);
        var first = EditTestHelper.SavedContent(screen.Score);
        Assert.True(ChooseOnBar(screen, panel, 3, EditorSidePanel.RepeatStart).Success);
        var oneBar = EditTestHelper.SavedContent(screen.Score);

        var result = ChooseOnBar(screen, panel, 5, EditorSidePanel.RepeatEnd);

        Assert.Equal("The repeat now goes from bar 3 to bar 5.", result.Message);
        Assert.Equal($"{before}3:S 5:E2{after}", RepeatSigns(screen.Score));
        var moved = EditTestHelper.SavedContent(screen.Score);
        Assert.True(screen.Undo().Success);
        Assert.Equal(oneBar, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(first, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.True(screen.Redo().Success);
        Assert.Equal(moved, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Repeat_TheStandInIsStillKnownAfterUndoAndRedo()
    {
        var (screen, panel) = Open(EightBars);
        Assert.True(ChooseOnBar(screen, panel, 3, EditorSidePanel.RepeatStart).Success);
        Assert.True(ChooseOnBar(screen, panel, 5, EditorSidePanel.RepeatEnd).Success);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Redo().Success);

        Assert.True(ChooseOnBar(screen, panel, 6, EditorSidePanel.RepeatEnd).Success);

        Assert.Equal("3:S 6:E2", RepeatSigns(screen.Score));
    }

    [Fact]
    public void Repeat_TheStandInIsTheBarItself_AlsoWhenBarsArePutInBeforeIt()
    {
        var (screen, panel) = Open(EightBars);
        Assert.True(ChooseOnBar(screen, panel, 3, EditorSidePanel.RepeatStart).Success);
        Assert.True(screen.Apply(new InsertBarsCommand(0, 1, cutsHeldNotes: true, isChosenByUser: true)).Success);

        Assert.True(ChooseOnBar(screen, panel, 6, EditorSidePanel.RepeatEnd).Success);

        Assert.Equal("4:S 6:E2", RepeatSigns(screen.Score));
    }

    [Fact]
    public void Repeat_ADeletedStandInBarIsForgotten()
    {
        var (screen, panel) = Open(EightBars);
        Assert.True(ChooseOnBar(screen, panel, 3, EditorSidePanel.RepeatStart).Success);
        Assert.True(screen.Apply(new DeleteBarsCommand(2, 2)).Success);

        Assert.True(ChooseOnBar(screen, panel, 5, EditorSidePanel.RepeatEnd).Success);

        Assert.Equal("5:E2", RepeatSigns(screen.Score));
    }

    [Theory]
    [InlineData("3", 3)]
    [InlineData("99", 99)]
    public void Repeat_TheMovedEndKeepsItsPlays(string plays, int count)
    {
        var (screen, panel) = Open(EightBars);
        Assert.True(ChooseOnBar(screen, panel, 3, EditorSidePanel.RepeatStart).Success);
        Assert.True(panel.Set(PanelField.RepeatPlays, plays).Success);

        Assert.True(ChooseOnBar(screen, panel, 5, EditorSidePanel.RepeatEnd).Success);

        Assert.Equal($"3:S 5:E{count}", RepeatSigns(screen.Score));
    }

    [Fact]
    public void Repeat_TheMovedEndKeepsACountAbove99()
    {
        var (screen, panel) = Open(EightBars);
        Assert.True(ChooseOnBar(screen, panel, 3, EditorSidePanel.RepeatStart).Success);
        screen.Score.MasterBars[2].RepeatCount = 100;

        var result = ChooseOnBar(screen, panel, 5, EditorSidePanel.RepeatEnd);

        Assert.True(result.Success, result.Message);
        Assert.Equal("3:S 5:E100", RepeatSigns(screen.Score));
    }

    [Fact]
    public void Repeat_EndFirstThenStart_LeavesARepeatOfOneBarFromTheFileAlone()
    {
        var (screen, panel) = Open("\\title \"T\" . " + PlainBar + "\\ro \\rc 2 " + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar + PlainBar);

        Assert.True(ChooseOnBar(screen, panel, 8, EditorSidePanel.RepeatEnd).Success);
        Assert.True(ChooseOnBar(screen, panel, 5, EditorSidePanel.RepeatStart).Success);

        Assert.Equal("2:S 2:E2 5:S 8:E2", RepeatSigns(screen.Score));
    }

    [Fact]
    public void Repeat_EndsHereAfterAFinishedRepeat_LeavesItAlone()
    {
        var (screen, panel) = Open(EightBars);
        Assert.True(ChooseOnBar(screen, panel, 1, EditorSidePanel.RepeatStart).Success);
        Assert.True(ChooseOnBar(screen, panel, 2, EditorSidePanel.RepeatEnd).Success);

        Assert.True(ChooseOnBar(screen, panel, 4, EditorSidePanel.RepeatEnd).Success);

        Assert.Equal("1:S 2:E2 4:E2", RepeatSigns(screen.Score));
    }

    [Fact]
    public void Repeat_ARepeatOfOneBarChosenAsSuch_IsLeftAlone()
    {
        var (screen, panel) = Open(EightBars);
        Assert.True(ChooseOnBar(screen, panel, 3, EditorSidePanel.RepeatStart).Success);
        Assert.True(ChooseOnBar(screen, panel, 3, EditorSidePanel.RepeatNone).Success);
        Assert.True(ChooseOnBar(screen, panel, 3, EditorSidePanel.RepeatBoth).Success);

        Assert.True(ChooseOnBar(screen, panel, 5, EditorSidePanel.RepeatEnd).Success);

        Assert.Equal("3:S 3:E2 5:E2", RepeatSigns(screen.Score));
    }

    [Fact]
    public void Repeat_EndsHereOnASecondEndingTakesThePlaysOfItsRepeat()
    {
        var (screen, panel) = Open(EightBars);
        IEditCommand[] commands = [RepeatCommand.End(1, 2), RepeatCommand.Start(0, true), new EndingCommand(1, 1, 1), new EndingCommand(2, 2, 2), new EndingCommand(3, 3, 4)];
        Assert.All(commands, command => Assert.True(screen.Apply(command).Success));

        var result = ChooseOnBar(screen, panel, 3, EditorSidePanel.RepeatEnd);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1:S 2:E3 3:E3", RepeatSigns(screen.Score));
    }

    [Theory]
    [InlineData("\\ro \\rc 3 ", 3)]
    [InlineData("\\rc 2 ", 2)]
    public void Repeat_StartsHereOnTheLastEndOfTheSong_KeepsItForEndsHere(string signs, int count)
    {
        var (screen, panel) = Open("\\title \"T\" . " + PlainBar + PlainBar + PlainBar + PlainBar + signs + PlainBar + PlainBar + PlainBar + PlainBar);
        var first = EditTestHelper.SavedContent(screen.Score);
        int stepsForStart = signs.Contains("\\ro", StringComparison.Ordinal) ? 0 : 1;

        var start = ChooseOnBar(screen, panel, 5, EditorSidePanel.RepeatStart);

        Assert.Equal("The repeat starts here. Go to its last bar and choose Ends here.", start.Message);
        Assert.True(start.Success);
        Assert.Equal(stepsForStart, screen.History.UndoSteps);
        Assert.True(ChooseOnBar(screen, panel, 8, EditorSidePanel.RepeatEnd).Success);
        Assert.Equal($"5:S 8:E{count}", RepeatSigns(screen.Score));
        while (screen.History.UndoSteps > 0)
        {
            Assert.True(screen.Undo().Success);
        }

        Assert.Equal(first, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Repeat_StartsHereOnTheEndOfALongerRepeat_IsRefused()
    {
        var (screen, panel) = Open("\\title \"T\" . " + PlainBar + PlainBar + PlainBar + PlainBar + "\\ro " + PlainBar + PlainBar + PlainBar + "\\rc 2 " + PlainBar);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = ChooseOnBar(screen, panel, 8, EditorSidePanel.RepeatStart);

        Assert.Equal("Bar 8 ends the repeat of bars 5 to 8. Take that repeat off first (None), then start the new one.", result.Message);
        Assert.False(result.Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Repeat_StartsHereOnBothSignsBeforeALaterRepeat_TakesTheEndAwayAsBefore()
    {
        var (screen, panel) = Open("\\title \"T\" . " + PlainBar + PlainBar + PlainBar + PlainBar + "\\ro \\rc 2 " + PlainBar + PlainBar + "\\ro " + PlainBar + "\\rc 2 " + PlainBar);

        Assert.True(ChooseOnBar(screen, panel, 5, EditorSidePanel.RepeatStart).Success);

        Assert.Equal("5:S 7:S 8:E2", RepeatSigns(screen.Score));
    }

    private static List<AlphaTab.Model.Beat> BeatsOfBarOne(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();

    [Fact]
    public void Octave_OfSelectedNotesThatDiffer_IsEmpty_AndAnyChoiceSetsThemAll()
    {
        var (screen, panel) = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.Equal("", panel.Value(PanelField.Octave));
        Assert.True(panel.Set(PanelField.Octave, "2").Success);

        // A2, B2 and F#3 with the capo: only F#3 has to come down.
        Assert.Equal([45, 47, 42], BeatsOfBarOne(screen).Select(beat => (int)beat.Notes[0].RealValue));
        Assert.Equal("2", panel.Value(PanelField.Octave));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Pitch_OfSelectedNotesThatDiffer_IsEmpty_AndTheNoteOfTheCursorSetsThemAll()
    {
        var (screen, panel) = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.Equal("", panel.Value(PanelField.Pitch));
        Assert.True(panel.Set(PanelField.Pitch, "A").Success);

        Assert.Equal([45, 45, 57], BeatsOfBarOne(screen).Select(beat => (int)beat.Notes[0].RealValue));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Length_OfSelectedBeatsThatDiffer_IsEmpty_AndTheFirstOnesLengthSetsThemAll()
    {
        var (screen, panel) = Open("\\title \"L\" . \\track \"Guitar\" \\instrument 25 :4 3.6 :8 0.5 2.4 :2 r |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.Equal("", panel.Value(PanelField.Length));
        Assert.True(panel.Set(PanelField.Length, "1/4").Success);

        Assert.All(BeatsOfBarOne(screen).Take(3), beat => Assert.Equal(AlphaTab.Model.Duration.Quarter, beat.Duration));
    }

    [Fact]
    public void AnEmptyText_OfABoxThatIsEmptyForDifferingNotes_ChangesNothing()
    {
        var (screen, panel) = Open("\\title \"E\" . \\track \"Guitar\" \\instrument 25 :4 3.6 :8 0.5 2.4 :2 r |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.True(panel.Set(PanelField.Length, "").Success);

        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void PitchOfTwoDrums_IsEmpty_AndAChoiceSetsBoth()
    {
        var (screen, panel) = Open("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 38 r r |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.Equal("", panel.Value(PanelField.Pitch));
        Assert.True(panel.Set(PanelField.Pitch, "Snare").Success);

        Assert.Equal("Snare", panel.Value(PanelField.Pitch));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Octave_OfSelectedNotesThatAreAllAlike_IsShown_AndChoosingItAgainLeavesNoUndoStep()
    {
        var (screen, panel) = Open("\\title \"A\" . \\track \"Guitar\" \\instrument 25 :4 3.6 3.6 r r |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.Equal("2", panel.Value(PanelField.Octave));
        Assert.True(panel.Set(PanelField.Octave, "2").Success);

        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Octave_WithTheCursorOnARest_WorksOnTheSelectedNotes()
    {
        var (screen, panel) = Open("\\title \"R\" . \\track \"Guitar\" \\instrument 25 :4 3.6 0.5 r r |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        screen.Cursor.MoveTo(BeatsOfBarOne(screen)[2], StaffKind.Standard, null, 60);

        Assert.Equal("2", panel.Value(PanelField.Octave));
        Assert.True(panel.Set(PanelField.Octave, "3").Success);

        Assert.Equal([55, 57], BeatsOfBarOne(screen).Take(2).Select(beat => (int)beat.Notes[0].RealValue));
    }

    [Fact]
    public void Read_GivesEveryFieldAsItIs_AndKeepsNoNotesForLater()
    {
        var (screen, panel) = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var fields = Enum.GetValues<PanelField>();

        var read = panel.Read(fields);

        Assert.Equal(fields.Select(panel.Value), read.Select(field => field.Value));
        Assert.Equal(fields.Select(field => panel.Choices(field).Count), read.Select(field => field.Choices.Count));
        Assert.True(panel.Set(PanelField.Octave, "2").Success);
        Assert.Equal("2", panel.Value(PanelField.Octave));
    }

}
