using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A track with a written pitch is spoken with the names its staff shows; Details keeps the sounding note and says the other one under it.</summary>
[Collection(AlphaTabCollection.Name)]
public class WrittenPitchNamesTests
{
    private const string HighE = "\\title \"T\" . \\track \"G\" :4 0.1 r r r |";
    private const string LowE = "\\title \"T\" . \\track \"G\" :4 0.6 r r r |";
    private const string Drums = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 38 r r r |";

    private static EditorScreen Open(string song, int displayTransposition, int stringNumber, bool concertPitch = false, StaffKind kind = StaffKind.Tab)
    {
        var score = TestSongs.FromAlphaTex(song);
        score.Tracks[0].Staves[0].DisplayTranspositionPitch = displayTransposition;
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetConcertPitch(concertPitch);
        screen.Cursor.MoveTo(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0], kind, stringNumber, 64);
        return screen;
    }

    private static string Spoken(EditorScreen screen) => SpokenCursor.Sentence(screen.Score, screen.Cursor, concertPitch: screen.ConcertPitch);

    private static EditorSidePanel Panel(EditorScreen screen) => new(screen, new EditorToolbar(screen));

    [Fact]
    public void ANoteOnTheTab_HasTheNameOfTheStaff_ThenWhatSounds()
    {
        var screen = Open(HighE, -2, stringNumber: 6);

        Assert.Equal("Bar 1, beat 1, string 1, fret 0, quarter note, F sharp, sounds E", Spoken(screen));
    }

    [Fact]
    public void ANoteOnTheStaff_HasTheNameOfTheStaffAsItsPlace_ThenWhatSounds()
    {
        var screen = Open(HighE, -2, stringNumber: 6, kind: StaffKind.Standard);

        Assert.Equal("Bar 1, beat 1, F sharp 4, quarter note, sounds E", Spoken(screen));
    }

    [Fact]
    public void Details_KeepsTheSoundingNote_AndSaysTheOneOfTheStaffUnderIt()
    {
        var panel = Panel(Open(HighE, -2, stringNumber: 6));

        Assert.Equal("E", panel.Value(PanelField.Pitch));
        Assert.Equal("4", panel.Value(PanelField.Octave));
        Assert.Equal("The staff shows this note as F#4.", panel.WrittenPitchText);
        Assert.True(panel.Set(PanelField.Pitch, "F#").Success);
        Assert.Equal("F#", panel.Value(PanelField.Pitch));
    }

    [Fact]
    public void TheEditorsStatusLine_SpeaksTheWrittenName()
    {
        var screen = Open(HighE, -2, stringNumber: 6);
        var toolbar = new EditorToolbar(screen);

        Assert.Contains("F sharp, sounds E", toolbar.Status().Spoken, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAltoSaxophoneInEFlat_IsSpokenInItsOwnKey()
    {
        var screen = Open("\\title \"T\" . \\track \"Sax\" \\ks Eb :4 4.2 r r r |", -9, stringNumber: 5);

        Assert.EndsWith("quarter note, C, sounds E flat", Spoken(screen), StringComparison.Ordinal);
    }

    [Fact]
    public void AGuitarWrittenTenBelowItsUsualShift_SaysDForTheOpenLowString()
    {
        var screen = Open(LowE, -10, stringNumber: 1);

        Assert.EndsWith("quarter note, D, sounds E", Spoken(screen), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HighE, -12, 6, false, "Bar 1, beat 1, string 1, fret 0, quarter note, E")]
    [InlineData(HighE, 0, 6, false, "Bar 1, beat 1, string 1, fret 0, quarter note, E")]
    [InlineData(HighE, -2, 6, true, "Bar 1, beat 1, string 1, fret 0, quarter note, E")]
    public void WithoutAWrittenPitch_TheSentenceAndTheDetailsAreAsBefore(string song, int shift, int stringNumber, bool concertPitch, string sentence)
    {
        var screen = Open(song, shift, stringNumber, concertPitch);

        Assert.Equal(sentence, Spoken(screen));
        Assert.Equal("", Panel(screen).WrittenPitchText);
    }

    [Fact]
    public void ADrumTrack_AndATrackWithoutNotationStaff_HaveNoOtherName()
    {
        var drums = TestSongs.FromAlphaTex(Drums).Tracks[0].Staves[0].Bars[0];
        var guitar = TestSongs.FromAlphaTex(HighE).Tracks[0].Staves[0];
        guitar.DisplayTranspositionPitch = -2;
        drums.Staff.DisplayTranspositionPitch = -2;

        Assert.Null(WrittenKeySignature.NoteShown(drums, 64));
        Assert.Equal(("F#", 4), WrittenKeySignature.NoteShown(guitar.Bars[0], 64));
        guitar.ShowStandardNotation = false;
        Assert.Null(WrittenKeySignature.NoteShown(guitar.Bars[0], 64));
    }

    [Fact]
    public void ThePanelsBoxes_ShowTheLine_AndReadItAsTheirHelp()
    {
        string show = AppSource.Method(AppSource.File("ViewModels", "EditorSidePanelViewModel.cs"), "public void Show(");

        Assert.Contains("source.WrittenPitchText", show);
        Assert.Contains("HelpText = writtenPitch;", show);
        Assert.Contains("LineBelow = writtenPitch;", show);
    }
}
