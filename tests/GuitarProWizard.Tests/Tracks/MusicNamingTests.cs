using GuitarProWizard.Core.Music;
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

    [Theory]
    [InlineData("guitars", InstrumentFamily.Guitars)]
    [InlineData(" SYNTH ", InstrumentFamily.Synth)]
    public void FamilyNamesParseInAnyCase(string text, InstrumentFamily expected)
    {
        Assert.True(InstrumentFamilies.TryParse(text, out var family));
        Assert.Equal(expected, family);
    }

    [Theory]
    [InlineData("Guitar")]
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
