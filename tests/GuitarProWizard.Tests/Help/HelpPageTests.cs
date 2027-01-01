using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Help;

public sealed class HelpPageTests
{
    [Fact]
    public void Parse_FirstCapitalsLine_IsTheTitle()
    {
        var blocks = HelpPage.Parse("SCORESHAPER - QUICK START\r\n\r\nSome words.\r\n");

        Assert.Equal(HelpBlockKind.Title, blocks[0].Kind);
        Assert.Equal(HelpBlockKind.Paragraph, blocks[1].Kind);
    }

    [Fact]
    public void Parse_CapitalsLineAfterABlankLine_IsAHeadingInNormalCase()
    {
        var blocks = HelpPage.Parse("Text before.\n\nGOOD TO KNOW\n- one\n");

        Assert.Equal(HelpBlockKind.Heading, blocks[1].Kind);
        Assert.Equal("Good to know", blocks[1].Text);
    }

    [Fact]
    public void Parse_CapitalsHeadingWithBracketedNote_KeepsTheNoteAsWritten()
    {
        var blocks = HelpPage.Parse("Text.\n\nDEMO OR FULL (what is the same, what is not)\nmore\n");

        Assert.Equal("Demo or full (what is the same, what is not)", blocks[1].Text);
    }

    [Fact]
    public void Parse_VersionLine_IsAHeading()
    {
        var blocks = HelpPage.Parse("TITLE\n\n1.2.2 (unreleased)\n- A change.\n");

        Assert.Equal(HelpBlockKind.Heading, blocks[1].Kind);
        Assert.Equal("1.2.2 (unreleased)", blocks[1].Text);
    }

    [Fact]
    public void Parse_NumberedCapitalsLine_IsAHeading()
    {
        var blocks = HelpPage.Parse("TITLE\n\n1. LICENSE\n   When you obtain the Software.\n");

        Assert.Equal(HelpBlockKind.Heading, blocks[1].Kind);
        Assert.Equal("1. License", blocks[1].Text);
    }

    [Fact]
    public void Parse_LongCapitalsLines_StayAParagraph()
    {
        string line = "THE SOFTWARE IS PROVIDED AS IS, WITHOUT WARRANTY OF ANY KIND, EXPRESS OR";

        var blocks = HelpPage.Parse("Text.\n\n" + line + "\nIMPLIED.\n");

        Assert.Equal(HelpBlockKind.Paragraph, blocks[1].Kind);
    }

    [Fact]
    public void Parse_WrappedLines_JoinIntoOneParagraph()
    {
        string first = "This sentence is long enough that a program wrapped it at the end of the line and";

        var blocks = HelpPage.Parse("Text.\n\n" + first + "\ncontinues here.\n");

        Assert.Equal(first + " continues here.", blocks[1].Text);
    }

    [Fact]
    public void Parse_ShortLines_KeepTheirLineBreaks()
    {
        var blocks = HelpPage.Parse("Text.\n\nCopyright (c) 2025, Someone\nLicense: MIT\n");

        Assert.Equal("Copyright (c) 2025, Someone\nLicense: MIT", blocks[1].Text);
    }

    [Fact]
    public void Parse_NoticeHeaderLines_KeepTheirBreaks()
    {
        string text = "Text.\n\nalphaTab 1.8.4 (reads and writes Guitar Pro and MIDI data)\n" +
                      "Copyright (c) 2025, Daniel Kuschny and Contributors that is a rather long line\n" +
                      "License: Mozilla Public License 2.0\n" +
                      "Source code: https://github.com/CoderLine/alphaTab (tag v1.8.4) and\n" +
                      "             https://www.nuget.org/packages/AlphaTab/1.8.4\n";

        var blocks = HelpPage.Parse(text);

        Assert.Equal(
            "alphaTab 1.8.4 (reads and writes Guitar Pro and MIDI data)\n" +
            "Copyright (c) 2025, Daniel Kuschny and Contributors that is a rather long line\n" +
            "License: Mozilla Public License 2.0\n" +
            "Source code: https://github.com/CoderLine/alphaTab (tag v1.8.4) and https://www.nuget.org/packages/AlphaTab/1.8.4",
            blocks[1].Text);
    }

    [Fact]
    public void Parse_NumberedBulletAndSubBulletItems_KeepMarkerAndLevel()
    {
        string text = "Text.\n\n1. First step that goes on for a good while so that the line wraps around the edge\n" +
                      "   and carries on.\n   - a sub item\n- A bullet\n";

        var blocks = HelpPage.Parse(text);

        Assert.Equal(new HelpBlock(HelpBlockKind.Item, "First step that goes on for a good while so that the line wraps around the edge and carries on.", "1.", 0), blocks[1]);
        Assert.Equal(new HelpBlock(HelpBlockKind.Item, "a sub item", "-", 1), blocks[2]);
        Assert.Equal(new HelpBlock(HelpBlockKind.Item, "A bullet", "-", 0), blocks[3]);
    }

    [Fact]
    public void Parse_ColumnTable_IsOneTableBlockWithItsLines()
    {
        string text = "Text.\n\n                | Free Demo | Full\n  --------------+-----------+-----\n  Songs         | 10        | No limit\n\nAfter.\n";

        var blocks = HelpPage.Parse(text);

        Assert.Equal(HelpBlockKind.Table, blocks[1].Kind);
        Assert.Equal(3, blocks[1].Text.Split('\n').Length);
        Assert.StartsWith("Songs", blocks[1].Text.Split('\n')[2], StringComparison.Ordinal);
        Assert.Equal("After.", blocks[2].Text);
    }

    [Fact]
    public void Parse_RuleLines_AreLeftOut_AndTurnTheLineAboveIntoAHeading()
    {
        var blocks = HelpPage.Parse("Text.\n\n==========\n1.1. Definitions\n---------------\nBody words.\n");

        Assert.Equal(HelpBlockKind.Heading, blocks[1].Kind);
        Assert.Equal("1.1. Definitions", blocks[1].Text);
        Assert.DoesNotContain(blocks, block => block.Text.Contains("---", StringComparison.Ordinal) || block.Text.Contains("===", StringComparison.Ordinal));
    }

    [Fact]
    public void SplitByLinks_FindsWebAddressesWithoutTheClosingPunctuation()
    {
        var parts = HelpPage.SplitByLinks("See (https://example.com/a) or https://example.org/b.");

        Assert.Equal(
            [("See (", false), ("https://example.com/a", true), (") or ", false), ("https://example.org/b", true), (".", false)],
            parts.Select(part => (part.Text, part.IsLink)));
    }

    [Fact]
    public void SplitByLinks_TextWithoutAddress_IsOnePart()
    {
        var parts = HelpPage.SplitByLinks("No address here.");

        Assert.Single(parts);
        Assert.False(parts[0].IsLink);
    }

    [Fact]
    public void Parse_AParagraphOfSeveralLinesBeforeALineOfEqualsSigns_StaysAParagraph()
    {
        string line = new string('a', 30) + " " + new string('b', 40);
        var blocks = HelpPage.Parse($"{line}\n{line}\n{line}\n=====\n");

        Assert.Equal(HelpBlockKind.Paragraph, blocks[0].Kind);
    }
}
