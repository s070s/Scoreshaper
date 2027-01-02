using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A dot inside a track name or file name does not end the bold first sentence of a notice (SS-QB13-C18-C02).</summary>
public class NoticeNamesTests
{
    private static int FirstStop(string notice) => notice.IndexOf(". ", StringComparison.Ordinal);

    [Fact]
    public void ADotInATrackName_IsNoFullStop()
    {
        string shown = NoticeNames.WithTrackNames("Select notes of the track Gtr. I - Paul Masvidal.", ["Gtr. I - Paul Masvidal"]);

        Assert.Equal(-1, FirstStop(shown));
        Assert.Equal("Select notes of the track Gtr.\u00A0I - Paul Masvidal.", shown);
        Assert.Equal(-1, FirstStop(NoticeNames.WithTrackNames("The track Paulo Jr. has one staff.", ["Paulo Jr."])));
        Assert.Equal(-1, FirstStop(NoticeNames.WithTrackNames("Dist. Gtr. 1 stays.", ["Gtr. 1", "Dist. Gtr. 1"])));
    }

    [Fact]
    public void ARealSecondSentence_KeepsItsNormalSpace_AndOtherSentencesStayAsTheyAre()
    {
        string shown = NoticeNames.WithTrackNames("Bar 2 differs in Gtr. 1. Only matching bars join.", ["Gtr. 1"]);

        Assert.Equal(shown.IndexOf(". Only", StringComparison.Ordinal), FirstStop(shown));
        Assert.Equal("Bar 2 differs. Nothing was changed.", NoticeNames.WithTrackNames("Bar 2 differs. Nothing was changed.", ["Gtr. 1", ".", ""]));
        Assert.Equal("Go! Now? Riff.gp5 is open. Done.", NoticeNames.WithName("Go! Now? Riff.gp5 is open. Done.", "Riff.gp5"));
        Assert.Equal("Go! Now? stays. Done.", NoticeNames.WithTrackNames("Go! Now? stays. Done.", ["Go! Now?"]));
    }

    [Fact]
    public void ADotInAFileName_IsNoFullStop_InTheSentencesAboutTheAudioFileAndTheMidiFile()
    {
        foreach (string shown in new[] { BackingAudioText.Added("01. Backing.mp3"), BackingAudioText.NotFound("01. Backing.mp3") })
        {
            Assert.True(FirstStop(shown) > shown.IndexOf("Backing.mp3", StringComparison.Ordinal), shown);
        }

        string added = BackingAudioText.Added("01. Backing.mp3");
        Assert.Equal(added.IndexOf(". The speed", StringComparison.Ordinal), FirstStop(added));
        Assert.Equal(-1, FirstStop(BackingAudioText.Reading("01. Backing.mp3")));
        Assert.Equal(-1, FirstStop(RollMidiImport.AddedLine(2, "01. Riff.mid", "")));

        string damaged = NoticeNames.WithName("Mr. Crowley.gp: The file is damaged and cannot be read. If you can open it, save it again.", "Mr. Crowley.gp");
        Assert.Equal(damaged.IndexOf(". If you can open it", StringComparison.Ordinal), FirstStop(damaged));
    }

    [Theory]
    [InlineData("m/Tears.gp", "The file is damaged. Get it again.", "", "Tears.gp: The file is damaged. Get it again.")]
    [InlineData("m/Tears.gp", "tears.gp is in use. Close it.", "", "tears.gp is in use. Close it.")]
    [InlineData("m/Mr. C.gp", "It is damaged.", "No. 2.gp", "Mr.\u00A0C.gp: It is damaged. No.\u00A02.gp is still open.")]
    public void ASongThatIsNotRead_IsNamedOnce_AndTheSongThatStaysToo(string path, string sentence, string openSong, string expected)
    {
        string about = NoticeNames.About(path, sentence);

        Assert.Equal(expected, EditorSongs.WithOpenSong(about, openSong));
    }

    [Fact]
    public void TheEditor_NamesTheSongThatIsStillOpen()
    {
        Assert.Contains("EditorSongs.WithOpenSong(result.Message, ", AppSource.File("ViewModels", "EditorViewModel.cs"));
    }

    [Fact]
    public void TheEditorsNotice_ShowsTheMessageWithItsTrackNamesKeptTogether()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("[NotifyPropertyChangedFor(nameof(ShownMessage))]", editor);
        Assert.Contains("public string ShownMessage => NoticeNames.WithTrackNames(heldMessage.Shown(Message),", editor);
        Assert.Contains("<local:NoticeText Message=\"{Binding ShownMessage}\" Repeats=\"{Binding MessageRepeats}\" />", AppSource.File("EditorView.xaml"));
    }
}
