using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>Hebrew is drawn in the order for the eye on sheets, the page and the piano roll, which all cut their texts with SheetFonts.Runs.</summary>
public class RightToLeftTests
{
    [Theory]
    [InlineData("שלום", "םולש")]
    [InlineData("שלום עולם", "םלוע םולש")]
    [InlineData("שלום (Live 2024)", "םולש (Live 2024)")]
    [InlineData("\u05E9\u05C1\u05B8\u05DC\u05D5\u05B9\u05DD", "\u05DD\u05D5\u05B9\u05DC\u05E9\u05C1\u05B8")]
    [InlineData("אב (גד) הו", "וה (דג) בא")]
    [InlineData("אב New York גד", "דג New York בא")]
    [InlineData("Intro (Live 2024) [x]", "Intro (Live 2024) [x]")]
    public void ATextIsCutInTheOrderForTheEye(string stored, string shown)
    {
        var typeface = SheetFonts.FindTypeface(["Segoe UI"], bold: false, italic: false);

        var runs = SheetFonts.Runs(stored, typeface);

        Assert.Equal(shown, string.Concat(runs.Select(run => run.Text)));
    }
}
