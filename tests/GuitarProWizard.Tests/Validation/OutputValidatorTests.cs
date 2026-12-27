using System.Text;
using GuitarProWizard.Core.Validation;
using GuitarProWizard.Tests.Midi;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Validation;

/// <summary>The checks of each written file, each with a bad file: a check that stops finding anything must turn a test red.</summary>
[Collection(AlphaTabCollection.Name)]
public class OutputValidatorTests
{
    private const string TwoBars = "\\title \"T\" . :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";

    // A MIDI header of one track and 96 ticks to the beat.
    private static readonly byte[] MidiHeader = [.. "MThd"u8, 0, 0, 0, 6, 0, 1, 0, 1, 0, 96];

    [Theory]
    [InlineData(3, 1, 8, "The reopened Guitar Pro file has 2 bars instead of 3.")]
    [InlineData(2, 2, 8, "The reopened Guitar Pro file has 1 tracks instead of 2.")]
    [InlineData(2, 1, 9, "The reopened Guitar Pro file has 8 notes instead of 9.")]
    public void AGuitarProFileWithLessThanExpected_IsNamedWithBothNumbers(int bars, int tracks, int notes, string expected)
    {
        byte[] bytes = TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(TwoBars));

        Assert.Equal(expected, OutputValidator.CheckGuitarPro(bytes, new ExpectedContent(bars, tracks, notes)));
    }

    [Theory]
    [InlineData("<score-partwise><part id=\"P1\"/></score-partwise>", 2)]
    [InlineData("<score-timewise><part id=\"P1\"/></score-timewise>", 1)]
    public void AMusicXmlFileWithAPartMissingOrAnotherRoot_DoesNotHoldTheSong(string xml, int tracks)
    {
        string problem = OutputValidator.CheckMusicXml(Encoding.UTF8.GetBytes(xml), tracks);

        Assert.Equal("The MusicXML output does not hold the song's tracks.", problem);
    }

    [Fact]
    public void BrokenMusicXml_CannotBeReopened()
    {
        string problem = OutputValidator.CheckMusicXml("<score-partwise><part>"u8.ToArray(), 1);

        Assert.Contains("The MusicXML output could not be reopened", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyTextTab_IsNamed() => Assert.Equal("The text tab output is empty.", OutputValidator.CheckTextTab([]));

    [Fact]
    public void AMidiFileOfItsHeaderOnly_IsEmpty() => Assert.Equal("The MIDI output is empty.", OutputValidator.CheckMidi(MidiHeader));

    [Fact]
    public void AMidiFileCutOffInItsFirstTrack_IsRefused()
    {
        byte[] whole = MidiTestFiles.BytesOf(MidiTestFiles.Chunk(MidiTestFiles.NoteEvents(0, 480, 60)));
        // The header, the start of the track and a part of its first event.
        byte[] cut = whole[..(MidiHeader.Length + 8 + 2)];

        Assert.Contains("The MIDI output could not be reopened", OutputValidator.CheckMidi(cut), StringComparison.Ordinal);
    }

    [Fact]
    public void AMidiFileWithOnlyAnUnknownChunk_HasNoTracks()
    {
        byte[] bytes = [.. MidiHeader, .. "XXXX"u8, 0, 0, 0, 0];

        Assert.Equal("The MIDI output has no tracks.", OutputValidator.CheckMidi(bytes));
    }

    [Fact]
    public void APdfWithoutItsStartMark_IsNamed()
    {
        byte[] bytes = "<</Type /Page>> %%EOF"u8.ToArray();

        Assert.Equal("The PDF sheet does not start like a PDF file.", OutputValidator.CheckPdf(bytes, 1));
    }

    [Fact]
    public void APdfWithoutItsEndMark_IsNamed()
    {
        byte[] bytes = "%PDF-1.4 <</Type /Page>>"u8.ToArray();

        Assert.Equal("The PDF sheet is not complete (its end mark is missing).", OutputValidator.CheckPdf(bytes, 1));
    }
}
