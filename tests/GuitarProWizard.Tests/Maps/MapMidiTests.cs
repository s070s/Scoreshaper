using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using static GuitarProWizard.Tests.Midi.MidiTestFiles;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Maps;

/// <summary>The song map in MIDI files: written as markers and texts, and read back.</summary>
[Collection(AlphaTabCollection.Name)]
public class MapMidiTests
{
    private const int FileBar = Midi.MidiTestFiles.Bar;

    private static ScaleChoice Scale(string text) => MapScaleText.Parse(text)!.Value.Choice;

    private static Score WithMap()
    {
        var score = TestSongs.FromAlphaTex("""
            \title "Map" \track "Guitar" \section "A" "Verse" 3.3.2 {ch "Am"} 3.3.2 | 3.3.1 | \ts 3 4 \tempo 90 \section "Strophe ä" 3.3.2 {d ch "F#m7/E"} | 3.3.2 {d}
            \track "Bass" 3.3.1 | 3.3.1 | 3.3.2 {d} | 3.3.2 {d}
            """);
        Do(score, new SetMapScaleCommand(default, Scale("E Lydian")));
        Do(score, new SetMapScaleCommand(new MapPlace(1, 1920), Scale("Gb Mine: Gb Ab Bb C")));
        Do(score, new SetMapChordCommand(new MapPlace(1, 1440), "C7"));
        return score;
    }

    private static void Do(Score score, IEditCommand command) => Assert.Equal("", command.Apply(score).Message);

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

    private static List<(long Tick, string Text)> EventsOf<T>(Score score) where T : BaseTextEvent =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents().Where(timed => timed.Event is T).Select(timed => (timed.Time, ((T)timed.Event).Text))];

    [Fact]
    public void AMapSavedAsMidiAndReadAgain_IsTheSame()
    {
        var score = WithMap();
        var warnings = new List<string>();

        var again = MidiImporter.ToScore(MidiWriter.ToBytes(score), warnings);

        Assert.Equal(TextOf(score), TextOf(again));
        Assert.Empty(warnings);
        Assert.Equal("", MidiSaveLosses.Sentence(score));
        Assert.Equal("Map", again.Title);
    }

    [Fact]
    public void TheMusicOfTheFile_IsTheSameWithAndWithoutAMap()
    {
        var score = WithMap();
        static List<string> MusicOf(Score song) =>
            [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(song))).GetTrackChunks().SelectMany(chunk => chunk.GetTimedEvents())
                .Where(timed => timed.Event is not (TextEvent or MarkerEvent)).Select(timed => timed.ToString()!)];
        var with = MusicOf(score);

        score.MasterBars.ToList().ForEach(bar => bar.Section = null);
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).ToList()
            .ForEach(beat => (beat.Text, beat.ChordId) = (null, null));

        Assert.Equal(MusicOf(score), with);
        Assert.Empty(EventsOf<MarkerEvent>(score));
    }

    [Fact]
    public void ARepeat_WritesItsEntriesAgain_AndTheOneInForceAfterAJump()
    {
        var score = TestSongs.FromAlphaTex("""\section "A" 3.3.1 {ch "Am"} | \ro \section "B" 3.3.1 | \rc 2 3.3.1 {ch "C"}""");

        const int WrittenBar = 3840;
        Assert.Equal([(0, "A"), (WrittenBar, "B"), (3 * WrittenBar, "B")], EventsOf<MarkerEvent>(score));
        Assert.Equal([(0, "Chord: Am"), (2 * WrittenBar, "Chord: C"), (3 * WrittenBar, "Chord: Am"), (4 * WrittenBar, "Chord: C")], EventsOf<TextEvent>(score));
    }

    [Fact]
    public void MarkersOfAFile_AreSectionsOfTheNearestBar_AndTextsOfOtherProgramsNoPartOfTheSong()
    {
        var chunk = Chunk(
        [
            (0, new MarkerEvent("A")), (FileBar + 10, new MarkerEvent("Verse")), (FileBar + 20, new MarkerEvent("Solo")), (FileBar * 2 - 10, new MarkerEvent("Chorus")),
            (FileBar * 9, new MarkerEvent("End")), (0, new TextEvent("made by a friend")), (0, new TextEvent("E Lydian")), ProgramAt(0, 30),
            .. NoteEvents(0, FileBar, 57), .. NoteEvents(FileBar, FileBar * 2, 57), .. NoteEvents(FileBar * 2, FileBar * 3, 57),
        ]);
        var warnings = new List<string>();

        var score = MidiImporter.ToScore(BytesOf(chunk), warnings);

        Assert.Equal([(0, "A"), (1, "Verse / Solo"), (2, "Chorus")], SongMap.Read(score).Sections.Select(section => (section.Bar, section.Name)));
        Assert.Equal("A", score.MasterBars[0].Section!.Marker);
        Assert.Equal(["Left out, because nothing plays any more at their place: marker End."], warnings);
        Assert.Empty(SongMap.Read(score).Scales);
        Assert.All(score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats), beat => Assert.Null(beat.Text));
    }

    [Fact]
    public void WhatTheFileCannotHold_IsNamedInOneSentence()
    {
        var score = TestSongs.FromAlphaTex("""3.3.2 {ch "xyz"} 3.3.2 {ch "Am"} | 3.3.1""");
        score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text = "softly";
        score.MasterBars[1].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 90, IsLinear = true });

        Assert.Equal(
            "A MIDI file does not hold: gradual tempo marks (1), chord names (1), texts (1). Use Save as with Guitar Pro (.gp) to keep them.",
            MidiSaveLosses.Sentence(score));
    }
}
