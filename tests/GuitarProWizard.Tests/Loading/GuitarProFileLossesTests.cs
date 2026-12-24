using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The look through an old .gp file before it is saved over: it names only what is really there and a save cannot keep.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class GuitarProFileLossesTests : IDisposable
{
    private readonly TempFolder folder = new("losses");

    public void Dispose() => folder.Dispose();

    private string SentenceFor(string elements, params string[] settings) =>
        GuitarProFileLosses.Sentence(GuitarProFiles.Write(folder, $"{Guid.NewGuid():N}.gp", elements, settings));

    private static string Track(string content) => $"<Tracks><Track id=\"0\">{content}</Track></Tracks>";

    private static string Automation(int type, int bar, string position = "0") =>
        $"<Automations><Automation><Type>DSPParam_{type}</Type><Bar>{bar}</Bar><Position>{position}</Position><Value>0.5</Value></Automation></Automations>";

    [Fact]
    public void SoundsEffectsVolumeChangesAndPageSettings_AreNamed()
    {
        string track = Track("<AudioEngineState>RSE</AudioEngineState><RSE><EffectChain><Effect id=\"A\" /></EffectChain></RSE>" + Automation(12, 5));

        string sentence = SentenceFor(track, "PageSetup/pageOrientation");

        Assert.Equal("Guitar Pro's own sounds, effects, volume changes and page settings in this file cannot be kept.", sentence);
    }

    [Theory]
    [InlineData(12, 0, "0", "")]
    [InlineData(12, 0, "0.5", "Volume changes in this file cannot be kept.")]
    [InlineData(11, 2, "0", "Pan changes in this file cannot be kept.")]
    public void VolumeAndPan_CountOnlyAfterTheStart(int type, int bar, string position, string expected)
    {
        Assert.Equal(expected, SentenceFor(Track(Automation(type, bar, position))));
    }

    [Theory]
    [InlineData("false", "The switched-off audio track in this file cannot be kept.")]
    [InlineData("true", "")]
    public void AnAudioTrack_IsNamedWhenItIsSwitchedOff(string enabled, string expected)
    {
        Assert.Equal(expected, SentenceFor($"<BackingTrack><Enabled>{enabled}</Enabled></BackingTrack>"));
    }

    [Theory]
    [InlineData(2, "000111", "The partial capo in this file cannot be kept.")]
    [InlineData(2, "000000", "")]
    [InlineData(0, "000111", "")]
    public void APartialCapo_NeedsAFretAndAString(int fret, string strings, string expected)
    {
        string staff = $"<Staves><Staff><Properties><Property name=\"PartialCapoFret\"><Fret>{fret}</Fret></Property>" +
            $"<Property name=\"PartialCapoStringFlags\"><Bitset>{strings}</Bitset></Property></Properties></Staff></Staves>";

        Assert.Equal(expected, SentenceFor(Track(staff)));
    }

    /// <summary>Two bars of two beats each; the note of beat 1 carries the mark and the note of the target beat is on the same string.</summary>
    private static string TwoBars(string mark, int targetBeat)
    {
        string OnString(string id, string extra) => $"<Note id=\"{id}\"><Properties><Property name=\"String\"><String>2</String></Property>{extra}</Properties></Note>";
        string Beat(int id) => id == 1 || id == targetBeat ? $"<Beat id=\"{id}\"><Notes>{id}</Notes></Beat>" : $"<Beat id=\"{id}\" />";
        return "<MasterBars><MasterBar><Bars>0</Bars></MasterBar><MasterBar><Bars>1</Bars></MasterBar></MasterBars>" +
            "<Bars><Bar id=\"0\"><Voices>0 -1 -1 -1</Voices></Bar><Bar id=\"1\"><Voices>1 -1 -1 -1</Voices></Bar></Bars>" +
            "<Voices><Voice id=\"0\"><Beats>0 1</Beats></Voice><Voice id=\"1\"><Beats>2 3</Beats></Voice></Voices>" +
            $"<Beats>{Beat(0)}{Beat(1)}{Beat(2)}{Beat(3)}</Beats><Notes>{OnString("1", mark)}{OnString($"{targetBeat}", "")}</Notes>";
    }

    [Theory]
    [InlineData("<Property name=\"HopoOrigin\"><Enable /></Property>", 3, true)]
    [InlineData("<Property name=\"HopoOrigin\"><Enable /></Property>", 2, false)]
    [InlineData("<Property name=\"Slide\"><Flags>1</Flags></Property>", 3, true)]
    [InlineData("<Property name=\"Slide\"><Flags>2</Flags></Property>", 2, false)]
    [InlineData("<Property name=\"Slide\"><Flags>4</Flags></Property>", 3, false)]
    public void ASlideOrHammerOn_IsNamedWithItsBar_WhenItsNoteComesAfterTheFirstBeatOfTheNextBar(string mark, int targetBeat, bool isLost)
    {
        string expected = isLost ? "Slides, hammer-ons or pull-offs to a later note (bar 1) in this file cannot be kept." : "";

        Assert.Equal(expected, SentenceFor(TwoBars(mark, targetBeat)));
    }

    [Fact]
    public void AFileScoreShaperWrote_GivesNoSentence()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 5.3{h} 7.3 5.3{sl} 7.3 | 3.6 3.6 3.6 3.6 |");
        string path = Path.Combine(folder.Path, "own.gp");
        File.WriteAllBytes(path, GuitarProWriter.ToBytes(score));

        Assert.Equal("", GuitarProFileLosses.Sentence(path));
    }

    [Fact]
    public void ADamagedFile_GivesWhatWasFoundUpToThere()
    {
        string damaged = Track("<AudioEngineState>RSE</AudioEngineState>") + "<Beats><Beat><FreeText>\u0011</FreeText></Beat></Beats>";

        Assert.Equal("Guitar Pro's own sounds in this file cannot be kept.", SentenceFor(damaged));
    }

    [Fact]
    public void AFileThatCannotBeRead_GivesNoSentence()
    {
        string notAZip = Path.Combine(folder.Path, "text.gp");
        File.WriteAllText(notAZip, "old song");
        string locked = GuitarProFiles.Write(folder, "locked.gp", GuitarProFiles.RealisticSound);
        using var hold = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Equal("", GuitarProFileLosses.Sentence(notAZip));
        Assert.Equal("", GuitarProFileLosses.Sentence(locked));
        Assert.Equal("", GuitarProFileLosses.Sentence(Path.Combine(folder.Path, "missing.gp")));
    }
}
