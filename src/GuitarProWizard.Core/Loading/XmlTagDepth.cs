namespace GuitarProWizard.Core.Loading;

/// <summary>
/// How deep the text is nested, read the way alphaTab's XmlParser reads it: a closing tag counts only where alphaTab sees one, never
/// in a text, a value, a comment or CDATA. In a .gpx the other files stand in front of the score and may hold a comment or a quote that
/// never ends, so there countsSkippedTags counts every opening tag, also in a part that is passed over.
/// </summary>
internal sealed class XmlTagDepth(bool countsSkippedTags)
{
    private enum Place { Text, AfterLessThan, AfterBang, Tag, BeforeValue, Value, EndTag, Comment, CharacterData, Declaration, Instruction }

    private const string CommentStart = "--";
    private const string CharacterDataStart = "[CDATA[";
    private const string DeclarationStart = "DOCTYPE";

    private Place place;
    private char previous;
    private char beforePrevious;
    private char quote;
    private string markup = "";
    private int brackets;
    private int depth;

    /// <summary>Whether the last sign read belongs to an opening tag, between its "<" and ">".</summary>
    public bool IsInTag => place is Place.Tag or Place.BeforeValue or Place.Value;

    public bool IsInEndTag => place == Place.EndTag;

    public int Read(char current)
    {
        if (countsSkippedTags && place != Place.AfterLessThan && previous == '<' && IsNameCharacter(current))
        {
            depth++;
        }

        Place next = Next(current);
        // The signs that open a part never close it as well ("<!-->" is no whole comment).
        bool entersPassedPart = next != place && next is Place.Comment or Place.CharacterData or Place.Instruction;
        beforePrevious = entersPassedPart ? '\0' : previous;
        previous = entersPassedPart ? '\0' : current;
        place = next;
        return depth;
    }

    private Place Next(char current) => place switch
    {
        Place.Text => current == '<' ? Place.AfterLessThan : Place.Text,
        Place.AfterLessThan => AfterLessThan(current),
        Place.AfterBang => AfterBang(current),
        Place.Tag => InTag(current),
        Place.BeforeValue => BeforeValue(current),
        Place.Value => current == quote ? Place.Tag : Place.Value,
        Place.EndTag => current switch { '>' => Place.Text, '<' => Place.AfterLessThan, _ => Place.EndTag },
        Place.Comment => current == '>' && previous == '-' && beforePrevious == '-' ? Place.Text : Place.Comment,
        Place.CharacterData => current == '>' && previous == ']' && beforePrevious == ']' ? Place.Text : Place.CharacterData,
        Place.Declaration => InDeclaration(current),
        _ => current == '>' && previous == '?' ? Place.Text : Place.Instruction,
    };

    private Place AfterLessThan(char current)
    {
        switch (current)
        {
            case ' ' or '\t' or '\r' or '\n' or '<':
                return Place.AfterLessThan;
            case '/':
                depth--;
                return Place.EndTag;
            case '!':
                markup = "";
                return Place.AfterBang;
            case '?':
                return Place.Instruction;
        }

        if (!IsNameCharacter(current))
        {
            // alphaTab stops here; binary signs of a song file that is no XML end up here too.
            return Place.Text;
        }

        depth++;
        return Place.Tag;
    }

    private Place AfterBang(char current)
    {
        markup += char.ToUpperInvariant(current);
        if (markup == CommentStart)
        {
            return Place.Comment;
        }

        if (markup == CharacterDataStart)
        {
            return Place.CharacterData;
        }

        // alphaTab passes over one more sign after the word DOCTYPE.
        if (markup.Length > DeclarationStart.Length && markup.StartsWith(DeclarationStart, StringComparison.Ordinal))
        {
            brackets = 0;
            return Place.Declaration;
        }

        bool mayStillBe = CommentStart.StartsWith(markup, StringComparison.Ordinal) || CharacterDataStart.StartsWith(markup, StringComparison.Ordinal)
            || DeclarationStart.StartsWith(markup, StringComparison.Ordinal);
        return mayStillBe ? Place.AfterBang : Place.Text;
    }

    private Place InTag(char current)
    {
        switch (current)
        {
            case '=':
                return Place.BeforeValue;
            case '<':
                return Place.AfterLessThan;
            case '>':
                depth -= previous == '/' ? 1 : 0;
                return Place.Text;
            default:
                return Place.Tag;
        }
    }

    /// <summary>alphaTab passes over everything between the = of a value and its opening quote.</summary>
    private Place BeforeValue(char current)
    {
        if (current is not ('"' or '\''))
        {
            return Place.BeforeValue;
        }

        quote = current;
        return Place.Value;
    }

    private Place InDeclaration(char current)
    {
        brackets += current == '[' ? 1 : current == ']' ? -1 : 0;
        return current == '>' && brackets == 0 ? Place.Text : Place.Declaration;
    }

    /// <summary>The signs alphaTab takes in the name of a tag.</summary>
    private static bool IsNameCharacter(char sign) => char.IsAsciiLetterOrDigit(sign) || sign is ':' or '.' or '_' or '-';
}
