using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Playback;

/// <summary>The bar the preview strip names: the bar as written, and the time through.</summary>
[Collection(AlphaTabCollection.Name)]
public class PlayedBarTests
{
    private const string Beats = " :4 1.6 1.6 1.6 1.6 | ";

    // Bars 2 and 3 are played twice: 1 2 3 2 3 4. A bar takes two seconds at 120 beats a minute.
    private const string Repeated = "\\tempo 120 . " + Beats + "\\ro" + Beats + "\\rc 2" + Beats + Beats;

    private static string GuitarProFile(TempFolder folder, string alphaTex)
    {
        string path = Path.Combine(folder.Path, "Song.gp");
        File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex)));
        return path;
    }

    private static string MidiFile(string guitarPro)
    {
        string path = Path.ChangeExtension(guitarPro, ".mid");
        File.WriteAllBytes(path, MidiWriter.ToBytes(ScoreReader.LoadFile(guitarPro), out _));
        return path;
    }

    private static NotePreview Preview(string path)
    {
        Assert.True(PartPlayback.TryReadSong([path], out var song, out var playedBars, out string problem), problem);
        return NotePreview.From(song!, playedBars);
    }

    [Theory]
    [InlineData(0.1, "Bar 1, beat 1")]
    [InlineData(2.1, "Bar 2, beat 1 (1st time)")]
    [InlineData(4.6, "Bar 3, beat 2 (1st time)")]
    [InlineData(6.1, "Bar 2, beat 1 (2nd time)")]
    [InlineData(8.1, "Bar 3, beat 1 (2nd time)")]
    [InlineData(10.1, "Bar 4, beat 1")]
    public void ARepeatedBar_KeepsItsWrittenNumberAndNamesTheTimeThrough(double seconds, string expected)
    {
        using var folder = new TempFolder("played");
        var preview = Preview(GuitarProFile(folder, Repeated));

        Assert.Equal(expected, preview.PlaceText(seconds));
    }

    [Fact]
    public void Endings_AreNamedByTheirWrittenBars()
    {
        using var folder = new TempFolder("played");
        var preview = Preview(GuitarProFile(folder, "\\tempo 120 . \\ro" + Beats + "\\ae 1 \\rc 2" + Beats + "\\ae 2" + Beats));

        Assert.Equal("Bar 2, beat 1", preview.PlaceText(2.1));
        Assert.Equal("Bar 1, beat 1 (2nd time)", preview.PlaceText(4.1));
        Assert.Equal("Bar 3, beat 1", preview.PlaceText(6.1));
    }

    [Fact]
    public void AMidiFile_TakesTheBarNumbersFromTheSongBesideIt()
    {
        using var folder = new TempFolder("played");
        var preview = Preview(MidiFile(GuitarProFile(folder, Repeated)));

        Assert.Equal("Bar 2, beat 1 (2nd time)", preview.PlaceText(6.1));
        Assert.Equal(4, preview.BarBeatAt(6.1).Bar);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMidiFileWithoutAReadableSong_CountsTheBarsAsPlayed(bool isDamaged)
    {
        using var folder = new TempFolder("played");
        string guitarPro = GuitarProFile(folder, Repeated);
        string midi = MidiFile(guitarPro);
        if (isDamaged)
        {
            File.WriteAllText(guitarPro, "damaged");
        }
        else
        {
            File.Delete(guitarPro);
        }

        var preview = Preview(midi);

        Assert.Equal("Bar 4, beat 1", preview.PlaceText(6.1));
    }
}
