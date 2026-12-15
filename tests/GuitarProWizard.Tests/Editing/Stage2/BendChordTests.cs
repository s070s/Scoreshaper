using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Bend several notes and the unison bend (SS-ED2-BEND-CHORD): only the selected notes of a chord bend, each with the same height; a unison bend needs two selected notes on neighbouring strings.</summary>
[Collection(AlphaTabCollection.Name)]
public class BendChordTests
{
    // Frets 5, 2 and 7 on strings 6, 5 and 4: the notes sound A2, B2 and D3 + 7 (A3); the first two are 2 semitones apart on neighbouring strings.
    private const string Chord = "\\title \"T\" . \\track \"G\" :4 (5.6 2.5 7.4) 6.6 7.6 8.6 |";
    private const string SamePitch = "\\title \"T\" . \\track \"G\" :4 (7.6 2.5) 6.6 7.6 8.6 |";
    private const string ThreeSemitones = "\\title \"T\" . \\track \"G\" :4 (5.6 3.5) 6.6 7.6 8.6 |";
    private const string SevenSemitones = "\\title \"T\" . \\track \"G\" :4 (5.6 7.5) 6.6 7.6 8.6 |";
    private const int LowFret = 5;
    private const int MiddleFret = 2;
    private const int HighFret = 7;
    private const int GapFret = 3;

    private static Beat FirstBeat(Score score) => score.Tracks[GuitarTrack].Staves[0].Bars[0].Voices[0].Beats[0];

    private static Note WithFret(Score score, int fret) => FirstBeat(score).Notes.First(note => (int)note.Fret == fret);

    private static List<SelectedItem> Selected(Score score, params int[] frets)
    {
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectNotes(frets.Select(fret => WithFret(score, fret)));
        return [.. screen.Selection.Items];
    }

    /// <summary>The bend of each note of the first chord, as "fret:first>last" or "fret:none", in fret order.</summary>
    private static string Bends(Score score) => string.Join(" ", FirstBeat(score).Notes.OrderBy(note => note.Fret).Select(note =>
        note.BendPoints is { Count: > 0 } points ? $"{note.Fret}:{points[0].Value}>{points[^1].Value}" : $"{note.Fret}:none"));

    [Fact]
    public void OneSelectedNoteOfAChord_BendsAlone_AndASaveKeepsItAndUndoPutsItBack()
    {
        var score = TestSongs.FromAlphaTex(Chord);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new GuitarBendCommand(Selected(score, MiddleFret), GuitarBendSettings.Default), Bends);

        Assert.Equal("2:0>4 5:none 7:none", applied);
    }

    [Fact]
    public void SeveralSelectedNotes_BendTogether_EachWithTheSameHeight_AndTheOtherNoteStays()
    {
        var score = TestSongs.FromAlphaTex(Chord);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new GuitarBendCommand(Selected(score, LowFret, HighFret), GuitarBendSettings.Default), Bends);

        Assert.Equal("2:none 5:0>4 7:0>4", applied);
    }

    [Fact]
    public void AUnisonBend_BendsTheLowerNoteUpToTheOther_WithTheGapAsItsHeight_AndASaveKeepsIt()
    {
        var score = TestSongs.FromAlphaTex(Chord);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new GuitarBendCommand(Selected(score, LowFret, MiddleFret), new GuitarBendSettings(GuitarBendKind.Unison, 0)), Bends);

        Assert.Equal("2:none 5:0>4 7:none", applied);
    }

    [Theory]
    [InlineData(new[] { LowFret }, "exactly two selected notes")]
    [InlineData(new[] { LowFret, MiddleFret, HighFret }, "exactly two selected notes")]
    [InlineData(new[] { LowFret, HighFret }, "neighbouring strings")]
    public void AUnisonBend_WithTheWrongNotes_IsRefusedInPlainWords_AndNothingChanges(int[] frets, string words)
    {
        var score = TestSongs.FromAlphaTex(Chord);

        var result = new GuitarBendCommand(Selected(score, frets), new GuitarBendSettings(GuitarBendKind.Unison, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.Contains(words, result.Message);
        Assert.Equal("2:none 5:none 7:none", Bends(score));
    }

    [Fact]
    public void AUnisonBend_OfTwoNotesOnDifferentBeats_IsRefused()
    {
        var score = TestSongs.FromAlphaTex(Chord);
        var items = new List<SelectedItem> { Beat(GuitarTrack, 0, 0), Beat(GuitarTrack, 0, 1) };

        var result = new GuitarBendCommand(items, new GuitarBendSettings(GuitarBendKind.Unison, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("exactly two selected notes of one chord", result.Message);
    }

    [Fact]
    public void AUnisonBend_OfTwoNotesWithTheSamePitch_IsRefused()
    {
        var score = TestSongs.FromAlphaTex(SamePitch);

        var result = new GuitarBendCommand(Selected(score, HighFret, MiddleFret), new GuitarBendSettings(GuitarBendKind.Unison, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("same pitch", result.Message);
    }

    [Fact]
    public void AUnisonBend_WithAGapAboveTheTracksBendUpLimit_IsRefusedWithTheSentenceThatNamesTheLimit()
    {
        var score = TestSongs.FromAlphaTex(ThreeSemitones);

        var result = new GuitarBendCommand(Selected(score, LowFret, GapFret), new GuitarBendSettings(GuitarBendKind.Unison, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("2 semitones up", result.Message);
        Assert.Equal("3:none 5:none", Bends(score));
    }

    [Fact]
    public void AUnisonBend_WithAGapOfMoreThanThreeTones_IsRefused()
    {
        var score = TestSongs.FromAlphaTex(SevenSemitones);

        var result = new GuitarBendCommand(Selected(score, LowFret, HighFret), new GuitarBendSettings(GuitarBendKind.Unison, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("A bend is 1/4 to 3 tones high.", result.Message);
    }

    [Fact]
    public void TheDialogsUnisonBend_RunsOnTheSelectedNotes_WithNoHeightToChoose()
    {
        var score = TestSongs.FromAlphaTex(Chord);
        var tool = EditorTools.Registry.ForId("guitar-bend")!;
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectNotes([WithFret(score, LowFret), WithFret(score, MiddleFret)]);

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields).With("type", GuitarBendKind.Unison.Name));

        Assert.True(result.Success, result.Message);
        Assert.Equal("2:none 5:0>4 7:none", Bends(score));
        Assert.Contains(GuitarBendKind.Unison.Name, GuitarBendTool.Fields[0].Choices!);
    }
}
