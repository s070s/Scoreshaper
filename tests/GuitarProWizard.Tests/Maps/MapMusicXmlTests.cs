using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Maps;

/// <summary>The song map in MusicXML files: sections as rehearsal marks, chords as harmony and scales as words, written and read back.</summary>
[Collection(AlphaTabCollection.Name)]
public class MapMusicXmlTests
{
    private const string Song = """
        \track "Guitar" \section "A" "Verse" 3.3.2 {ch "Am"} 3.3.2 | 3.3.1 | \ts 3 4 \tempo 90 \section "Chorus" 3.3.2 {d ch "F#m7/E"} | 3.3.2 {d}
        \track "Bass" 3.3.1 {ch "Am"} | 3.3.1 | 3.3.2 {d} | 3.3.2 {d}
        """;

    private static ScaleChoice Scale(string text) => MapScaleText.Parse(text)!.Value.Choice;

    private static void Do(Score score, IEditCommand command) => Assert.Equal("", command.Apply(score).Message);

    private static Score WithMap()
    {
        var score = TestSongs.FromAlphaTex(Song);
        Do(score, new SetMapScaleCommand(default, Scale("E Lydian")));
        Do(score, new SetMapScaleCommand(new MapPlace(1, 1920), Scale("Gb Mine: Gb Ab Bb C")));
        Do(score, new SetMapChordCommand(new MapPlace(1, 1440), "C7"));
        return score;
    }

    private static List<string> TextOf(Score score)
    {
        var map = SongMap.Read(score);
        return
        [
            .. map.Tempos.Select(tempo => tempo.ToString()), .. map.Meters.Select(meter => meter.ToString()), .. map.Sections.Select(section => section.ToString()),
            .. map.Scales.Select(scale => $"{scale.Place} {MapScaleText.Format(scale.Choice)}"), .. map.Chords.Select(chord => $"{chord.Place} {chord.Name}"),
            .. score.MasterBars.Select(bar => bar.KeySignature.ToString()),
        ];
    }

    private static int[] NoteCounts(Score score) => [.. score.Tracks.Select(track => track.Staves[0].Bars.Sum(bar => bar.Voices.Sum(voice => voice.Beats.Sum(beat => beat.Notes.Count))))];

    [Fact]
    public void AMapSavedAsMusicXmlAndReadAgain_IsTheSame()
    {
        var score = WithMap();

        var written = MusicXmlWriter.Write(score);
        var again = ScoreReader.Load(written.Bytes);

        Assert.Equal(TextOf(score), TextOf(again));
        Assert.Equal(NoteCounts(score), NoteCounts(again));
        Assert.Equal("Am", again.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Chord!.Name);
        Assert.Empty(written.Notices);
    }

    [Fact]
    public void EachEntry_StandsAtItsBarAndBeat()
    {
        var document = XDocument.Load(new MemoryStream(MusicXmlWriter.Write(WithMap()).Bytes));
        var content = MusicXmlContent.TryRead(MusicXmlWriter.Write(WithMap()).Bytes)!;

        var chords = content.Parts[0].Items.Where(item => item.Element.Name.LocalName == "harmony").Select(item => (item.Bar, item.Ticks, item.Element.Element("kind")!.Value));
        Assert.Equal([(0, 0.0, "minor"), (1, 1440.0, "dominant"), (2, 0.0, "minor-seventh")], chords);
        var words = content.Parts[0].Directions.Where(item => item.Element.Descendants("words").Any()).Select(item => (item.Bar, item.Ticks, item.Element.Descendants("words").Single().Value));
        Assert.Equal([(0, 0.0, "E Lydian"), (1, 1920.0, "Gb Mine: Gb Ab Bb C (beat 3)")], words);
        Assert.Equal(["A Verse", "Chorus"], document.Descendants("rehearsal").Select(mark => mark.Value));
        Assert.Equal("E", document.Descendants("bass-step").Single().Value);
    }

    [Fact]
    public void EveryKindOfChord_ComesBackWithItsName()
    {
        string[] roots = ["C", "F#", "Bb", "B"];
        var names = ChordQualities.All.Append(ChordQualities.Power)
            .SelectMany((quality, index) => new[] { roots[index % roots.Length] + quality.Suffix, $"{roots[(index + 1) % roots.Length]}{quality.Suffix}/Eb" })
            .Concat(["Cadd9", "C(no3)", "G7b9", "Ab6/9", "C7#9/E", "Abm7b5"]).Where(name => BarChords.Parse(name) is not null).ToList();
        var score = TestSongs.FromAlphaTex(string.Join(" | ", names.Select(name => $$"""3.3.1 {ch "{{name}}"}""")));

        var again = ScoreReader.Load(MusicXmlWriter.Write(score).Bytes);

        Assert.Equal(names, SongMap.Read(again).Chords.Select(chord => chord.Name));
    }

    [Fact]
    public void TheChordsOfATransposingPart_AreWrittenWhereItsNotesAre_AndComeBackAsTheySound()
    {
        var score = TestSongs.FromAlphaTex("""\track "Sax" \staff {score} \ks f C4.2 {ch "Bb7"} C4.2 {ch "C/E"} | C4.1""");
        score.Tracks[0].Staves[0].DisplayTranspositionPitch = -2;
        Do(score, new SetMapChordCommand(new MapPlace(1, 960), "Gm"));

        byte[] file = MusicXmlWriter.Write(score).Bytes;

        Assert.Equal(["C", "D", "A"], XDocument.Load(new MemoryStream(file)).Descendants("root-step").Select(step => step.Value));
        Assert.Equal(["Bb7", "C/E", "Gm"], SongMap.Read(ScoreReader.Load(file)).Chords.Select(chord => chord.Name));
    }

    [Fact]
    public void WhatTheFileCannotHold_IsNamedInOneSentence()
    {
        var score = TestSongs.FromAlphaTex("""3.3.2 {ch "xyz"} 3.3.2 {ch "Am"} | 3.3.1""");
        score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text = "softly";
        score.MasterBars[1].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 90, IsLinear = true });

        Assert.StartsWith("The MusicXML file does not hold: gradual tempo mark (1), chord name (1), text (1).", Assert.Single(MusicXmlWriter.Write(score).Notices));
    }
}
