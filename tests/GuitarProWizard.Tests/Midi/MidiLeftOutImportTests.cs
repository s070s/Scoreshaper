using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using static GuitarProWizard.Tests.Midi.MidiTestFiles;

namespace GuitarProWizard.Tests.Midi;

[Collection(AlphaTabCollection.Name)]
public sealed class MidiLeftOutImportTests
{
    private const string Start = "Not taken over from this MIDI file: ";

    private static List<string> Warnings(byte[] midi)
    {
        var warnings = new List<string>();
        MidiImporter.ToScore(midi, warnings);
        return warnings;
    }

    [Fact]
    public void Import_NamesEverythingThatIsLeftOutInOneWarning()
    {
        var chunk = Chunk(
        [
            (0, new LyricEvent("la")), (0, new MarkerEvent("Chorus")), ProgramAt(0, 0), Control(0, 32, 1), Control(0, 64, 127),
            .. NoteEvents(0, Bar, 57), Control(Quarter, 7, 50), Control(Quarter, 11, 90),
        ]);

        Assert.Equal([Start + "the pedal, lyrics, markers, volume or pan changes, expression and sound variations."], Warnings(BytesOf(chunk)));
    }

    [Fact]
    public void Import_SettingsAtTheStart_GiveNoWarning()
    {
        var chunk = Chunk(
        [
            ProgramAt(0, 0), Control(0, 0, 0), Control(0, 32, 0), Control(0, 7, 100), Control(0, 10, 64), Control(0, 11, 127), Control(0, 64, 0),
            .. NoteEvents(0, Bar, 57), Control(Quarter, 7, 100),
        ]);

        Assert.Empty(Warnings(BytesOf(chunk)));
    }

    [Fact]
    public void Import_TheAppsOwnFile_GivesNoWarningAboutLeftOutThings() =>
        Assert.DoesNotContain(Warnings(MidiWriter.ToBytes(TrackSongs.GuitarBassDrums())), warning => warning.StartsWith(Start, StringComparison.Ordinal));

    [Fact]
    public void TheEditorGetsTheWarningWithTheOpenedSong()
    {
        using var folder = new TempFolder("midi-pedal");
        string path = Path.Combine(folder.Path, "Pedal.mid");
        File.WriteAllBytes(path, BytesOf(Chunk([Control(0, 64, 127), .. NoteEvents(0, Bar, 57)])));

        var song = EditorSongs.Open(path, "", "").Song!;

        Assert.Contains(Start + "the pedal.", song.Warnings);
    }
}
