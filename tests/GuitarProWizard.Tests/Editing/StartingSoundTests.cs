using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A track can list one sound and start with another on its first beat: the one it starts with is the track's sound.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class StartingSoundTests
{
    private const int Distortion = 30;
    private const int CleanGuitar = 27;

    private static Score Song(int listedSound, int? startingSound)
    {
        var score = TestSongs.FromAlphaTex("\\track \"Guitar\" :4 1.6 2.6 3.6 4.6 |");
        score.Tracks[0].PlaybackInfo.Program = listedSound;
        // alphaTex puts its own sound on the first beat; a file may have none.
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Automations.Clear();
        if (startingSound is { } sound)
        {
            score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Automations.Add(Automation.BuildInstrumentAutomation(false, 0, sound));
        }

        return score;
    }

    private static string PanelSound(Score score)
    {
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        return new EditorSidePanel(screen, new EditorToolbar(screen)).Value(PanelField.Instrument);
    }

    private static int PreviewProgram(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return MidiFile.Read(stream).GetTrackChunks().SelectMany(chunk => chunk.Events).OfType<ProgramChangeEvent>().Single().ProgramNumber;
    }

    [Fact]
    public void DetailsAndTrackList_NameTheSoundTheTrackStartsWith()
    {
        var score = Song(Distortion, CleanGuitar);
        var clean = Song(CleanGuitar, null);

        Assert.Equal(PanelSound(clean), PanelSound(score));
        Assert.Equal(AddTrackChoices.SoundNameOf(clean.Tracks[0]), AddTrackChoices.SoundNameOf(score.Tracks[0]));
    }

    [Fact]
    public void PreviewAndMusicXml_UseTheSoundTheTrackStartsWith()
    {
        var score = Song(Distortion, CleanGuitar);

        Assert.Equal(CleanGuitar, PreviewProgram(EditorPlayback.PreviewRunMidi(score.Tracks[0], [60], 480, 480, TrackLevels.Of(score.Tracks[0]))!));
        Assert.Contains($"<midi-program>{CleanGuitar + 1}</midi-program>", Encoding.UTF8.GetString(MusicXmlWriter.Write(score).Bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void ChoosingTheListedSound_IsTaken_AndChoosingTheStartingOneIsRefused()
    {
        var score = Song(Distortion, CleanGuitar);

        Assert.False(new ChangeSoundCommand(0, CleanGuitar).Apply(score).Success);
        Assert.True(new ChangeSoundCommand(0, Distortion).Apply(score).Success);
    }

    [Fact]
    public void GuitarProSave_DoesNotCallTheStartingSoundAChange()
    {
        var score = Song(Distortion, CleanGuitar);

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        Assert.DoesNotContain(GuitarProSounds.ChangedParts(score, reopened), part => part.StartsWith("the sound of the track", StringComparison.Ordinal));
    }
}
