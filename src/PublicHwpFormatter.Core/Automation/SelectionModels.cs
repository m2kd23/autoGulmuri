namespace PublicHwpFormatter.Core.Automation;

/// <summary>Native 한글 List/Para/Pos coordinates. They are not screen coordinates.</summary>
public readonly record struct HwpPosition(int List, int Para, int Pos)
{
    public bool IsInSameParagraphAs(HwpPosition other) => List == other.List && Para == other.Para;
}

/// <summary>
/// Text obtained only from the current block selection. If IncludesParagraphStart is false,
/// the formatter must not reach outside the user's selection to inspect or replace indentation.
/// </summary>
public sealed record SelectedParagraph(
    HwpPosition Start,
    HwpPosition End,
    string Text,
    bool IncludesParagraphStart);

public sealed record SelectionSnapshot(
    HwpPosition SelectionStart,
    HwpPosition SelectionEnd,
    IReadOnlyList<SelectedParagraph> Paragraphs);
