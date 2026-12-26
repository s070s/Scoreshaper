using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Export;

/// <summary>The note names a Guitar Pro save writes: the written note by the key the staff shows, the sounding note by the key of the song.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class GpifNoteNameTests
{
    private const string ScoreEntry = "Content/score.gpif";

    private static string Gpif(byte[] file)
    {
        using var zip = new ZipArchive(new MemoryStream(file));
        using var reader = new StreamReader(zip.GetEntry(ScoreEntry)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>The names of one of the two pitches of every note, in file order, without octaves.</summary>
    private static string Names(byte[] file, string property) => string.Join(" ",
        Regex.Matches(Gpif(file), $"<Property name=\"{property}\">\\s*<Pitch>\\s*<Step>([A-G])</Step>\\s*<Accidental>([^<]*)</Accidental>")
            .Select(match => match.Groups[1].Value + match.Groups[2].Value));

    private static List<int> Pitches(Score score) => [.. TrackSongs.Notes(score.Tracks[0]).Select(note => (int)note.RealValue)];

    /// <summary>Saves, opens and saves again: both files name the notes as wanted and keep every pitch.</summary>
    private static void AssertNames(Score score, string concert, string written)
    {
        var pitches = Pitches(score);

        byte[] first = GuitarProWriter.ToBytes(score);
        var opened = ScoreReader.Load(first);
        byte[] second = GuitarProWriter.ToBytes(opened);

        Assert.Equal(concert, Names(first, "ConcertPitch"));
        Assert.Equal(written, Names(first, "TransposedPitch"));
        Assert.Equal(pitches, Pitches(opened));
        Assert.Equal(concert, Names(second, "ConcertPitch"));
        Assert.Equal(written, Names(second, "TransposedPitch"));
        Assert.Equal(pitches, Pitches(ScoreReader.Load(second)));
    }

    private static Score Song(string key, string frets) =>
        TestSongs.FromAlphaTex($"\\ks {key} . " + string.Join(" ", frets.Split(' ').Select(fret => $":4 {fret}.1")) + " |");

    [Theory]
    [InlineData("F", "0", 2, "E", "F#")]
    [InlineData("E", "11", 2, "D#", "E#")]
    [InlineData("Bb", "5", 9, "A", "F#")]
    [InlineData("F", "5 0", 9, "A E", "F# C#")]
    [InlineData("C", "8 1 3", 3, "C F G", "Eb Ab Bb")]
    [InlineData("Gb", "7", 0, "Cb", "Cb")]
    [InlineData("F#", "1", 0, "E#", "E#")]
    [InlineData("Bb", "11 6", 0, "Eb Bb", "Eb Bb")]
    [InlineData("Eb", "11 6", 0, "Eb Bb", "Eb Bb")]
    public void ANote_IsNamedByTheKeyItIsShownIn(string key, string frets, int writtenSemitones, string concert, string written)
    {
        var score = Song(key, frets);
        if (writtenSemitones != 0)
        {
            Assert.True(new SetWrittenPitchCommand(0, writtenSemitones).Apply(score).Success);
        }

        AssertNames(score, concert, written);
    }

    [Fact]
    public void ForcedSharpsAndFlats_Stay()
    {
        var score = Song("C", "2 4 11");
        var notes = TrackSongs.Notes(score.Tracks[0]).ToList();
        notes[0].AccidentalMode = NoteAccidentalMode.ForceFlat;
        notes[1].AccidentalMode = NoteAccidentalMode.ForceSharp;
        notes[2].AccidentalMode = NoteAccidentalMode.ForceFlat;

        AssertNames(score, "Gb G# Eb", "Gb G# Eb");
    }

    [Fact]
    public void ForcedBSharpAndCFlat_KeepThePitch()
    {
        var score = Song("C", "8 7");
        var notes = TrackSongs.Notes(score.Tracks[0]).ToList();
        notes[0].AccidentalMode = NoteAccidentalMode.ForceSharp;
        notes[1].AccidentalMode = NoteAccidentalMode.ForceFlat;

        AssertNames(score, "B# Cb", "B# Cb");
    }

    [Fact]
    public void ASongWhoseNamesWereRight_IsNotChanged()
    {
        var score = Song("C", "0 1 2 4");
        string fromAlphaTab = Gpif(AlphaTabBytes.ExportGuitarPro(score));

        Assert.Equal(fromAlphaTab, GpifNoteNames.Write(fromAlphaTab, score));
    }
}
