namespace PublicHwpFormatter.Core.Formatting;

public enum ParagraphDisposition
{
    Convert,
    NoLeadingSpace,
    TooManyLeadingSpaces,
    LeadingTab,
    AlreadyFormatted,
    EmptyOrWhitespace,
    NoMatchingRule,
}

public sealed record ParagraphPlan(
    ParagraphDisposition Disposition,
    int LeadingSpaces,
    FormatLevel? Level,
    string ReplacementText)
{
    public bool ShouldConvert => Disposition == ParagraphDisposition.Convert;
}

/// <summary>
/// Pure rule evaluator. It deliberately counts only U+0020; tabs and indentation properties
/// never match a conversion rule.
/// </summary>
public static class ParagraphFormatter
{
    public static ParagraphPlan Plan(string selectedParagraphText, FormatterSettings settings)
    {
        ArgumentNullException.ThrowIfNull(selectedParagraphText);
        ArgumentNullException.ThrowIfNull(settings);

        settings.Validate();

        if (string.IsNullOrWhiteSpace(selectedParagraphText))
        {
            return new(ParagraphDisposition.EmptyOrWhitespace, 0, null, string.Empty);
        }

        var leadingSpaces = CountLeadingNormalSpaces(selectedParagraphText);
        // A tab is never equivalent to a configured 0-space rule.
        if (leadingSpaces == 0 && selectedParagraphText[0] == '\t')
        {
            return new(ParagraphDisposition.NoLeadingSpace, 0, null, string.Empty);
        }

        if (StartsWithExistingMarker(selectedParagraphText, leadingSpaces, settings.Levels))
        {
            return new(ParagraphDisposition.AlreadyFormatted, 0, null, string.Empty);
        }

        // A tab following spaces is indentation mixed with text. Do not reinterpret it as a level.
        if (leadingSpaces < selectedParagraphText.Length && selectedParagraphText[leadingSpaces] == '\t')
        {
            return new(ParagraphDisposition.LeadingTab, leadingSpaces, null, string.Empty);
        }

        var level = settings.FindLevel(leadingSpaces);
        if (level is null)
        {
            if (leadingSpaces == 0)
            {
                return new(ParagraphDisposition.NoLeadingSpace, 0, null, string.Empty);
            }

            var disposition = leadingSpaces > settings.Levels.Max(x => x.LeadingSpaces)
                ? ParagraphDisposition.TooManyLeadingSpaces
                : ParagraphDisposition.NoMatchingRule;
            return new(disposition, leadingSpaces, null, string.Empty);
        }

        // The user's U+0020 characters stay at the left of the marker. Every level uses one
        // separator after its marker, including the third-level hyphen.
        return new(ParagraphDisposition.Convert, leadingSpaces, level, level.Marker + " ");
    }

    private static int CountLeadingNormalSpaces(string value)
    {
        var index = 0;
        while (index < value.Length && value[index] == ' ')
        {
            index++;
        }

        return index;
    }

    private static bool StartsWithExistingMarker(string value, int leadingSpaces, IEnumerable<FormatLevel> levels)
    {
        var afterIndent = value[leadingSpaces..];
        return levels.Any(level => afterIndent.StartsWith(level.Marker, StringComparison.Ordinal))
            // Compatibility with documents converted by an earlier build.
            || afterIndent.StartsWith("○", StringComparison.Ordinal);
    }
}
