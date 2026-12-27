using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Tests.Tracks;

[Collection(AlphaTabCollection.Name)]
public class MusicNamingTests
{
    [Theory]
    [InlineData("C4", 60)]
    [InlineData("c4", 60)]
    [InlineData("C#4", 61)]
    [InlineData("Db4", 61)]
    [InlineData("Cb4", 59)]
    [InlineData("A4", 69)]
    [InlineData("E1", 28)]
    [InlineData("C-1", 0)]
    [InlineData("G9", 127)]
    public void NoteNamesParse(string text, int expected)
    {
        Assert.True(NoteNames.TryParse(text, out int pitch));
        Assert.Equal(expected, pitch);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("H4")]
    [InlineData("C")]
    [InlineData("C#")]
    [InlineData("G#9")]
    [InlineData("Cb-1")]
    [InlineData("C4x")]
    public void InvalidNoteNamesFail(string? text)
    {
        Assert.False(NoteNames.TryParse(text, out _));
    }

    // A Persian, an Arabic, a Thai and a full-width 2.
    [Theory]
    [InlineData("\u06F2")]
    [InlineData("\u0662")]
    [InlineData("\u0E52")]
    [InlineData("\uFF12")]
    public void DigitsOfOtherScripts_AreNotNotes(string digit)
    {
        var settings = new WizardSettings();
        settings.Pitch.Retune = RetuneTarget.Custom;
        settings.Pitch.CustomTuning = $"D{digit} A2 D3 G3 B3 E4";

        Assert.False(NoteNames.TryParse($"D{digit}", out _));
        Assert.False(Tunings.TryParseCustom(settings.Pitch.CustomTuning, out _, out _));
        Assert.False(PitchRanges.TryParse($"C{digit}-B4, C5-", out _, out _));
        Assert.Contains(SettingsValidator.Validate(settings), problem => problem.Field == "Pitch.CustomTuning");
    }

    [Theory]
    [InlineData(60, "C4")]
    [InlineData(61, "C#4")]
    [InlineData(0, "C-1")]
    [InlineData(127, "G9")]
    public void NoteNamesFromPitch(int pitch, string expected)
    {
        Assert.Equal(expected, NoteNames.ToName(pitch));
    }

    [Fact]
    public void FamiliesComeFromSoundDrumsAndName()
    {
        var score = TrackSongs.GuitarBassDrums();
        var piano = TrackSongs.Build("\\track \"Piano\" \\instrument 0 :4 C4 r r r |").Tracks[0];
        var singer = TrackSongs.Build("\\track \"Lead Vox\" :4 0.6 r r r |").Tracks[0];

        Assert.Equal(InstrumentFamily.Guitars, InstrumentFamilies.Of(score.Tracks[0]));
        Assert.Equal(InstrumentFamily.Bass, InstrumentFamilies.Of(score.Tracks[1]));
        Assert.Equal(InstrumentFamily.Drums, InstrumentFamilies.Of(score.Tracks[2]));
        Assert.Equal(InstrumentFamily.Keys, InstrumentFamilies.Of(piano));
        Assert.Equal(InstrumentFamily.Vocals, InstrumentFamilies.Of(singer));
    }

    // Five syllables under seven single notes; the same five syllables under seven chords.
    private const string SungLine = "\\lyrics \"Ev-ery night I dream\" :4 0.1 2.1 3.1 5.1 | 3.1 2.1 0.1 r |";
    // The same words on a sound without strings, such as a choir pad.
    private const string SungNotes = "\\lyrics \"Ev-ery night I dream\" :4 C4 D4 E4 F4 | E4 D4 C4 r |";
    private const string StrummedLine = "\\lyrics \"Ev-ery night I dream\" :4 (0.6 2.5 2.4) (0.6 2.5 2.4) (3.6 5.5 5.4) (3.6 5.5 5.4) | (0.6 2.5 2.4) (0.6 2.5 2.4) (0.6 2.5 2.4) r |";

    [Theory]
    [InlineData("\\track \"Timo Kotipelto\" " + SungLine, InstrumentFamily.Vocals)]
    [InlineData("\\track \"Malcolm Young\" " + StrummedLine, InstrumentFamily.Guitars)]
    [InlineData("\\track \"Lead Vocals\" :4 0.1 r r r |", InstrumentFamily.Vocals)]
    [InlineData("\\track \"Voice 2 (Axl, Izzy, Duff)\" :4 0.1 r r r |", InstrumentFamily.Vocals)]
    [InlineData("\\track \"Voc.\" :4 0.1 r r r |", InstrumentFamily.Vocals)]
    [InlineData("\\track \"Lead Guitar\" " + SungLine, InstrumentFamily.Guitars)]
    [InlineData("\\track \"Drums\" \\instrument percussion \\lyrics \"one two three\" :4 36 38 42 r |", InstrumentFamily.Drums)]
    [InlineData("\\track \"Geoff Tate\" \\instrument 85 :4 C4 r r r |", InstrumentFamily.Vocals)]
    [InlineData("\\track \"Keyboard\" \\instrument 85 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Vocoder\" \\instrument 81 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"background\" \\instrument 85 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Background Vocals\" \\instrument 85 :4 C4 r r r |", InstrumentFamily.Vocals)]
    [InlineData("\\track \"Choir\" \\instrument 52 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Choir\" \\instrument 53 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Choir\" \\instrument 54 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Choir\" \\instrument 85 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Pad\" \\instrument 52 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Pad\" \\instrument 53 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Pad\" \\instrument 54 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Keyboard\" \\instrument 52 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Keyboard\" \\instrument 53 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Keyboard\" \\instrument 54 :4 C4 r r r |", InstrumentFamily.Synth)]
    [InlineData("\\track \"Backing Vocals\" \\instrument 52 :4 C4 r r r |", InstrumentFamily.Vocals)]
    [InlineData("\\track \"Coros\" \\instrument 52 :4 C4 r r r |", InstrumentFamily.Vocals)]
    [InlineData("\\track \"Vokal\" \\instrument 52 :4 C4 r r r |", InstrumentFamily.Vocals)]
    [InlineData("\\track \"Vokál\" \\instrument 52 :4 C4 r r r |", InstrumentFamily.Vocals)]
    [InlineData("\\track \"Timo Kotipelto\" \\instrument 52 " + SungNotes, InstrumentFamily.Vocals)]
    [InlineData("\\track \"Choir\" \\instrument 52 " + SungNotes, InstrumentFamily.Vocals)]
    [InlineData("\\track \"Voice (from audio)\" \\instrument 54 :4 C4 r r r |", InstrumentFamily.Vocals)]
    // An instrument named by the track keeps its sound's family, also with words under it (R12-U03-001).
    [InlineData("\\track \"Clarinet\" \\instrument 71 " + SungNotes, InstrumentFamily.Winds)]
    [InlineData("\\track \"Alto Sax 1\" \\instrument 65 " + SungNotes, InstrumentFamily.Winds)]
    [InlineData("\\track \"Violin\" \\instrument 40 " + SungNotes, InstrumentFamily.Strings)]
    [InlineData("\\track \"Ukulele\" \\instrument 24 " + SungLine, InstrumentFamily.Guitars)]
    [InlineData("\\track \"7-string\" \\instrument 24 " + SungLine, InstrumentFamily.Guitars)]
    [InlineData("\\track \"Violin Voice\" \\instrument 40 " + SungNotes, InstrumentFamily.Vocals)]
    public void VocalTracksAreFoundByNameVoiceSoundAndLyrics(string trackText, InstrumentFamily expected)
    {
        var track = TrackSongs.Build(trackText).Tracks[0];

        Assert.Equal(expected, InstrumentFamilies.Of(track));
    }

    [Theory]
    [InlineData(SungLine)]
    [InlineData(StrummedLine)]
    public void TestLinesCarryLyrics(string line)
    {
        var track = TrackSongs.Build("\\track \"Guitar\" " + line).Tracks[0];

        int beatsWithLyrics = ScoreFacts.AllBeats(track).Count(beat => beat.Lyrics != null && beat.Lyrics.Any(text => text.Length > 0));
        Assert.Equal(5, beatsWithLyrics);
    }

    [Theory]
    [InlineData("guitars", InstrumentFamily.Guitars)]
    [InlineData(" SYNTH ", InstrumentFamily.Synth)]
    public void FamilyNamesParseInAnyCase(string text, InstrumentFamily expected)
    {
        Assert.True(InstrumentFamilies.TryParse(text, out var family));
        Assert.Equal(expected, family);
    }

    [Theory]
    [InlineData("Guitarz")]
    [InlineData("Guitarss")]
    [InlineData("Bas")]
    [InlineData("3")]
    [InlineData("")]
    public void UnknownFamilyNamesFail(string text)
    {
        Assert.False(InstrumentFamilies.TryParse(text, out _));
    }

    [Fact]
    public void PitchRangesParse()
    {
        Assert.True(PitchRanges.TryParse("E1-B2, C3-B4, C5-", out var ranges, out string error), error);

        Assert.Equal(
            [new PitchRange("E1-B2", 28, 47), new PitchRange("C3-B4", 48, 71), new PitchRange("C5-", 72, null)],
            ranges);
    }

    [Fact]
    public void PitchRangesAllowNegativeOctaves()
    {
        Assert.True(PitchRanges.TryParse("C-1-B0", out var ranges, out _));

        Assert.Equal(new PitchRange("C-1-B0", 0, 23), ranges[0]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("C5-, C3-B4")]
    [InlineData("C3-B4, A4-C5")]
    [InlineData("B4-C3")]
    [InlineData("X1-B2")]
    [InlineData("C3")]
    public void InvalidPitchRangesGiveClearError(string text)
    {
        Assert.False(PitchRanges.TryParse(text, out _, out string error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void SplitNoteMakesLowAndHigh()
    {
        Assert.Equal([new PitchRange("Low", 0, 59), new PitchRange("High", 60, null)], PitchRanges.FromSplitNote(60));
    }
}
