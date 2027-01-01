using System.Text;
using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Help;

public enum HelpBlockKind { Title, Heading, Paragraph, Item, Table }

/// <summary>One piece of a help page. Marker is "1.", "a." or "-" for an item; Level is 0, or 1 for an item under another item.</summary>
public sealed record HelpBlock(HelpBlockKind Kind, string Text, string Marker = "", int Level = 0);

/// <summary>A part of a line of text: plain words, or a web address that can be clicked.</summary>
public sealed record HelpTextPart(string Text, bool IsLink);

/// <summary>
/// Turns the plain help texts that also ship as files (quick start, version history, license, notices) into blocks the
/// window shows as a page: headings, items, paragraphs without the hard line wraps, tables, and clickable addresses.
/// </summary>
public static partial class HelpPage
{
    private const int HeadingMaxLength = 60;

    /// <summary>A line shorter than this is not a wrapped line, so the next line stays on a new line.</summary>
    private const int WrappedLineMinLength = 60;

    /// <summary>A line that starts like this is a new line of a credit block, never the rest of a wrapped line.</summary>
    private static readonly string[] CreditLineStarts = ["Copyright", "License:", "Source code:"];

    private const int IndentOfSubItem = 2;

    [GeneratedRegex(@"^(\d+\.|[a-z]\.|-)\s+(\S.*)$")]
    private static partial Regex ItemPattern();

    [GeneratedRegex(@"^\d+\.\d+\.\d+(\s.*)?$")]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"^(\d+\.\s+)(.+)$")]
    private static partial Regex NumberedPattern();

    [GeneratedRegex(@"^\s*[=-]{3,}$")]
    private static partial Regex RulePattern();

    [GeneratedRegex(@"^\s*-{3,}(\+-{3,})*$")]
    private static partial Regex TableSeparatorPattern();

    [GeneratedRegex(@"https?://[^\s<>"")]+")]
    private static partial Regex AddressPattern();

    public static List<HelpBlock> Parse(string text)
    {
        var parser = new Parser();
        foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
        {
            parser.AddLine(line.TrimEnd());
        }

        return parser.Finish();
    }

    /// <summary>Splits a line at its web addresses; a full stop or comma right after an address is not part of it.</summary>
    public static List<HelpTextPart> SplitByLinks(string text)
    {
        var parts = new List<HelpTextPart>();
        int position = 0;
        foreach (Match match in AddressPattern().Matches(text))
        {
            string address = match.Value.TrimEnd('.', ',', ';', ':');
            if (match.Index > position)
            {
                parts.Add(new HelpTextPart(text[position..match.Index], false));
            }

            parts.Add(new HelpTextPart(address, true));
            position = match.Index + address.Length;
        }

        if (position < text.Length || parts.Count == 0)
        {
            parts.Add(new HelpTextPart(text[position..], false));
        }

        return parts;
    }

    private sealed class Parser
    {
        private readonly List<HelpBlock> blocks = [];
        private readonly StringBuilder pendingText = new();
        private HelpBlockKind pendingKind = HelpBlockKind.Paragraph;
        private string pendingMarker = "";
        private int pendingLevel;
        private int pendingLineCount;
        private int lastLineLength;
        private bool hasPending;
        private bool previousWasBlank = true;

        public void AddLine(string line)
        {
            if (line.Length == 0)
            {
                Flush();
                previousWasBlank = true;
                return;
            }

            bool wasBlank = previousWasBlank;
            previousWasBlank = false;
            string trimmed = line.Trim();
            if (pendingKind == HelpBlockKind.Table && hasPending && IsTableLine(line))
            {
                AddToPending(line, keepLineBreak: true);
                return;
            }

            if (RulePattern().IsMatch(line))
            {
                TurnSingleLineIntoHeading();
                return;
            }

            if (line.Contains(" | ", StringComparison.Ordinal))
            {
                Flush();
                StartPending(HelpBlockKind.Table, "", 0, line, line.Length);
                return;
            }

            if (wasBlank && !char.IsWhiteSpace(line[0]) && TryAddTitleOrHeading(trimmed))
            {
                return;
            }

            AddTextLine(line, trimmed);
        }

        public List<HelpBlock> Finish()
        {
            Flush();
            return blocks;
        }

        private static bool IsTableLine(string line) =>
            line.Contains(" | ", StringComparison.Ordinal) || TableSeparatorPattern().IsMatch(line);

        private bool TryAddTitleOrHeading(string line)
        {
            bool isFirst = blocks.Count == 0;
            if (IsCapitals(line))
            {
                Flush();
                blocks.Add(isFirst
                    ? new HelpBlock(HelpBlockKind.Title, line)
                    : new HelpBlock(HelpBlockKind.Heading, ToNormalCase(line)));
                return true;
            }

            if (VersionPattern().IsMatch(line) && line.Length <= HeadingMaxLength)
            {
                Flush();
                blocks.Add(new HelpBlock(HelpBlockKind.Heading, line));
                return true;
            }

            var numbered = NumberedPattern().Match(line);
            if (numbered.Success && IsCapitals(numbered.Groups[2].Value) && line.Length <= HeadingMaxLength)
            {
                Flush();
                blocks.Add(new HelpBlock(HelpBlockKind.Heading, numbered.Groups[1].Value + ToNormalCase(numbered.Groups[2].Value)));
                return true;
            }

            return false;
        }

        /// <summary>True for "NEEDS" and "DEMO OR FULL (what is the same)": no small letters before the bracket, at least two letters.</summary>
        private static bool IsCapitals(string line)
        {
            if (line.Length > HeadingMaxLength)
            {
                return false;
            }

            string capitalsPart = CapitalsPart(line);
            return capitalsPart.Count(char.IsLetter) >= 2 && !capitalsPart.Any(char.IsLower);
        }

        private static string CapitalsPart(string line)
        {
            int bracket = line.IndexOf(" (", StringComparison.Ordinal);
            return bracket < 0 ? line : line[..bracket];
        }

        private static string ToNormalCase(string line)
        {
            string capitalsPart = CapitalsPart(line);
            string rest = line[capitalsPart.Length..];
            char[] letters = capitalsPart.ToLowerInvariant().ToCharArray();
            int firstLetter = Array.FindIndex(letters, char.IsLetter);
            letters[firstLetter] = char.ToUpperInvariant(letters[firstLetter]);
            return new string(letters) + rest;
        }

        private void AddTextLine(string line, string trimmed)
        {
            var item = ItemPattern().Match(trimmed);
            if (item.Success)
            {
                Flush();
                int indent = line.Length - line.TrimStart().Length;
                StartPending(HelpBlockKind.Item, item.Groups[1].Value, indent >= IndentOfSubItem ? 1 : 0, item.Groups[2].Value, trimmed.Length);
                return;
            }

            bool continuesItem = hasPending && pendingKind == HelpBlockKind.Item && char.IsWhiteSpace(line[0]);
            bool continuesParagraph = hasPending && pendingKind == HelpBlockKind.Paragraph;
            if (continuesItem || continuesParagraph)
            {
                bool startsCreditLine = CreditLineStarts.Any(start => trimmed.StartsWith(start, StringComparison.Ordinal));
                AddToPending(trimmed, keepLineBreak: lastLineLength < WrappedLineMinLength || startsCreditLine);
                return;
            }

            Flush();
            StartPending(HelpBlockKind.Paragraph, "", 0, trimmed, trimmed.Length);
        }

        private void StartPending(HelpBlockKind kind, string marker, int level, string firstLine, int lineLength)
        {
            pendingKind = kind;
            pendingMarker = marker;
            pendingLevel = level;
            pendingText.Clear();
            pendingText.Append(firstLine);
            pendingLineCount = 1;
            lastLineLength = lineLength;
            hasPending = true;
        }

        private void AddToPending(string line, bool keepLineBreak)
        {
            pendingLineCount++;
            pendingText.Append(keepLineBreak ? '\n' : ' ');
            pendingText.Append(pendingKind == HelpBlockKind.Table ? line : line.Trim());
            lastLineLength = line.Trim().Length;
        }

        /// <summary>A line with a row of = or - under it is a heading; a rule under anything longer is only a separator.</summary>
        private void TurnSingleLineIntoHeading()
        {
            // Wrapped lines are joined with a space, so the lines are counted and not looked for in the text.
            bool isSingleLine = hasPending && pendingKind == HelpBlockKind.Paragraph && pendingLineCount == 1;
            if (!isSingleLine)
            {
                Flush();
                return;
            }

            string heading = pendingText.ToString();
            hasPending = false;
            blocks.Add(new HelpBlock(HelpBlockKind.Heading, heading));
        }

        private void Flush()
        {
            if (!hasPending)
            {
                return;
            }

            hasPending = false;
            string text = pendingKind == HelpBlockKind.Table ? WithoutCommonIndent(pendingText.ToString()) : pendingText.ToString();
            blocks.Add(new HelpBlock(pendingKind, text, pendingMarker, pendingLevel));
        }

        private static string WithoutCommonIndent(string table)
        {
            string[] lines = table.Split('\n');
            int indent = lines.Where(line => line.Trim().Length > 0).Min(line => line.Length - line.TrimStart().Length);
            return string.Join('\n', lines.Select(line => line.Length >= indent ? line[indent..] : line));
        }
    }
}
