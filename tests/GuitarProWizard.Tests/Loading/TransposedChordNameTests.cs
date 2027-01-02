using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The chord names of a transposing part follow its notes: the song keeps the sounding names, the drawing shows the written ones.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TransposedChordNameTests
{
    private const double PageWidth = 1100;

    private const string BFlat = "<transpose><chromatic>-2</chromatic></transpose>";

    private static readonly string[] Harmonies =
    [
        "<root><root-step>D</root-step></root><kind>major</kind>",
        "<root><root-step>A</root-step></root><kind>dominant</kind><bass><bass-step>C</bass-step><bass-alter>1</bass-alter></bass>",
        "<root><root-step>G</root-step></root><kind>major</kind>",
    ];

    /// <summary>Three bars of a part with D, A7/C# and G above its notes, and a guitar without names.</summary>
    private static Score Load(string transpose)
    {
        const string Note = "<note><pitch><step>D</step><octave>5</octave></pitch><duration>4</duration><voice>1</voice><type>whole</type></note>";
        string Bars(bool named) => string.Concat(Harmonies.Select((harmony, index) =>
            $"<measure number=\"{index + 1}\">"
            + (index == 0 ? $"<attributes><divisions>1</divisions><key><fifths>{(named ? 2 : 0)}</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time>"
                + $"<clef><sign>G</sign><line>2</line></clef>{(named ? transpose : "")}</attributes>" : "")
            + (named ? $"<harmony>{harmony}</harmony>" : "") + Note + "</measure>"));
        return ScoreReader.Load(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list>"
            + "<score-part id=\"P1\"><part-name>Trumpet</part-name></score-part><score-part id=\"P2\"><part-name>Guitar</part-name></score-part></part-list>"
            + $"<part id=\"P1\">{Bars(true)}</part><part id=\"P2\">{Bars(false)}</part></score-partwise>"));
    }

    /// <summary>A part with D in each of three bars, played on a B flat trumpet, from bar 2 on a flute (as it sounds) and from bar 3 on an alto saxophone in E flat.</summary>
    private static Score LoadWithChangesOfInstrument()
    {
        string[] transposes = [BFlat, "<transpose><chromatic>0</chromatic></transpose>", "<transpose><chromatic>-9</chromatic></transpose>"];
        string bars = string.Concat(transposes.Select((transpose, index) =>
            $"<measure number=\"{index + 1}\"><attributes><divisions>1</divisions><key><fifths>0</fifths></key>"
            + (index == 0 ? "<time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef>" : "")
            + $"{transpose}</attributes><harmony>{Harmonies[0]}</harmony>"
            + "<note><pitch><step>D</step><octave>5</octave></pitch><duration>4</duration><voice>1</voice><type>whole</type></note></measure>"));
        return ScoreReader.Load(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list>"
            + $"<score-part id=\"P1\"><part-name>Winds</part-name></score-part></part-list><part id=\"P1\">{bars}</part></score-partwise>"));
    }

    [Fact]
    public void APartThatChangesItsInstrument_MovesEachNameByTheInstrumentOfItsBar()
    {
        var score = LoadWithChangesOfInstrument();

        Assert.Equal([72, 74, 65], NamedBeats(score).Select(beat => (int)beat.Notes[0].RealValue));
        Assert.Equal(["C", "D", "F"], Names(score));
        Assert.Equal(["C", "D", "F"], Names(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void TheChordBoxWindow_TellsBothKeys_OfAStaffWithAWrittenPitch()
    {
        var score = Load(BFlat);

        Assert.Equal("The song sounds in C Major; this track is written in D Major.", new ChordBoxWindowState(NamedBeats(score)[0]).WrittenKeyLine);
        Assert.Equal("", new ChordBoxWindowState(NamedBeats(score)[0], concertPitch: true).WrittenKeyLine);
        Assert.Equal("", new ChordBoxWindowState(score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0]).WrittenKeyLine);
    }

    private static List<Beat> NamedBeats(Score score) => [.. score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].Beats[0])];

    private static List<string> Names(Score score) => [.. NamedBeats(score).Select(beat => beat.Chord?.Name ?? "")];

    [Fact]
    public void ATransposingPart_HoldsTheSoundingNames_WhichTheToolsOfAnotherTrackFollow()
    {
        var score = Load(BFlat);

        Assert.Equal(["C", "G7/B", "F"], Names(score));
        var unknown = new List<string>();
        var chords = BarChords.Read(score, score.Tracks[1].Staves[0], 0, 3, "", unknown);
        Assert.Equal([BarChords.Parse("C"), BarChords.Parse("G7/B"), BarChords.Parse("F")], chords);
        Assert.Empty(unknown);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<transpose><chromatic>0</chromatic><octave-change>1</octave-change></transpose>")]
    public void APartAsItSounds_OrAnOctaveAway_KeepsItsNames(string transpose)
    {
        Assert.Equal(["D", "A7/C#", "G"], Names(Load(transpose)));
    }

    [Fact]
    public void AGuitarProSong_KeepsItsNames_WhateverItsWrittenPitch()
    {
        var score = Load(BFlat);
        score.Tracks[0].Staves[0].DisplayTranspositionPitch = -14;

        Assert.Equal(["C", "G7/B", "F"], Names(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ForADrawing_TheNamesAreMovedToTheWrittenPitch_AndPutBack()
    {
        var score = Load(BFlat);

        var shown = WrittenKeySignature.ShowChordNames(score.Tracks[0].Staves[0].Bars);

        Assert.Equal(["D", "A7/C#", "G"], Names(score));
        WrittenKeySignature.RestoreChordNames(shown);
        Assert.Equal(["C", "G7/B", "F"], Names(score));
    }

    private static string Pixels(IEnumerable<SKPicture> pictures) => string.Concat(pictures.Select(picture =>
    {
        using var bitmap = new SKBitmap((int)Math.Ceiling(picture.CullRect.Width), (int)Math.Ceiling(picture.CullRect.Height));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawPicture(picture);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bitmap.Bytes));
    }));

    private static string Page(Score score, string firstName, bool concertPitch)
    {
        NamedBeats(score)[0].Chord!.Name = firstName;
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, concertPitch: concertPitch);
        return Pixels(page.DrawWindow(0).Select(line => line.Picture));
    }

    private static string Print(Score score, string firstName, bool concertPitch)
    {
        NamedBeats(score)[0].Chord!.Name = firstName;
        return Pixels(SheetRenderer.Draw(score, new SheetSettings().WithConcertPitch(concertPitch), PageWidth).Pieces.Select(piece => piece.Picture));
    }

    // C sharp and D flat are written as the same name a tone higher, so equal pictures show that the names are moved.
    [Fact]
    public void ThePageAndThePrint_ShowTheMovedNames_ButNotWithConcertPitch_AndLeaveTheSongAlone()
    {
        var score = Load(BFlat);

        Assert.Equal(Page(score, "C#", false), Page(score, "Db", false));
        Assert.NotEqual(Page(score, "C#", true), Page(score, "Db", true));
        Assert.Equal(Print(score, "C#", false), Print(score, "Db", false));
        Assert.NotEqual(Print(score, "C#", true), Print(score, "Db", true));
        Assert.Equal(["Db", "G7/B", "F"], Names(score));
    }
}
