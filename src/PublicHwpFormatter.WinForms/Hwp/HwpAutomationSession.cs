using System.Globalization;
using PublicHwpFormatter.Core.Automation;
using PublicHwpFormatter.Core.Formatting;

namespace PublicHwpFormatter.WinForms.Hwp;

/// <summary>
/// Direct COM editor. It uses only documented 한글 Automation APIs: selection positions,
/// InitScan/GetText, SelectText, InsertText and CharShape. It never touches clipboard,
/// keyboard state, mouse position, files, or network resources.
/// </summary>
internal sealed class HwpAutomationSession
{
    private const int MoveScanPosition = 201;
    private const int ScanOnlySelectedBlock = 0x00FF;
    private const int MaximumScanSegments = 10_000;
    private readonly dynamic _hwp;

    public HwpAutomationSession(object automationObject)
    {
        _hwp = automationObject ?? throw new ArgumentNullException(nameof(automationObject));
    }

    public void EnsureOpenDocument()
    {
        try
        {
            dynamic documents = _hwp.XHwpDocuments;
            if (Convert.ToInt32(documents.Count, CultureInfo.InvariantCulture) < 1)
            {
                throw new NoOpenHwpDocumentException();
            }
        }
        catch (NoOpenHwpDocumentException)
        {
            throw;
        }
        catch (Exception exception) when (IsComRelated(exception))
        {
            throw new NoOpenHwpDocumentException();
        }
    }

    public bool HasNonEmptySelection()
    {
        try
        {
            dynamic startSet = _hwp.CreateSet("ListParaPos");
            dynamic endSet = _hwp.CreateSet("ListParaPos");
            var hasSelection = Convert.ToBoolean(_hwp.GetSelectedPosBySet(startSet, endSet), CultureInfo.InvariantCulture);
            return hasSelection && ReadPosition(startSet) != ReadPosition(endSet);
        }
        catch (Exception exception) when (IsComRelated(exception))
        {
            return false;
        }
    }

    public SelectionSnapshot ReadSelectedParagraphs()
    {
        dynamic startSet = _hwp.CreateSet("ListParaPos");
        dynamic endSet = _hwp.CreateSet("ListParaPos");
        var hasSelection = Convert.ToBoolean(_hwp.GetSelectedPosBySet(startSet, endSet), CultureInfo.InvariantCulture);
        var selectionStart = ReadPosition(startSet);
        var selectionEnd = ReadPosition(endSet);

        if (!hasSelection || selectionStart == selectionEnd)
        {
            throw new NoHwpSelectionException();
        }

        // In HWP 2024, InitScan(0x00FF) can merge every selected paragraph into a single
        // scan segment. For a normal same-list selection, GetTextFile(TEXT, saveblock) keeps
        // the paragraph boundaries and leading U+0020 characters. Build exact per-paragraph
        // positions from that block before falling back to the lower-level scanner.
        var exportedBlockText = TryReadSelectedBlockText();
        var exportedParagraphs = TryBuildSameListParagraphs(selectionStart, selectionEnd, exportedBlockText);
        if (exportedParagraphs is not null)
        {
            return new SelectionSnapshot(selectionStart, selectionEnd, exportedParagraphs);
        }

        var paragraphs = new List<SelectedParagraph>();
        var current = new ParagraphAccumulator(selectionStart, IsParagraphStartPosition(selectionStart.Pos));
        var scanStarted = false;

        try
        {
            // Option 0 scans normal text. Range 0xFF limits the scan to the current block.
            _hwp.InitScan(0x00, ScanOnlySelectedBlock, 0, 0, -1, -1);
            scanStarted = true;

            var reachedScanEnd = false;
            for (var segmentCount = 0; segmentCount < MaximumScanSegments; segmentCount++)
            {
                var state = GetText(out var text);
                if (state is 0 or 1) // no data / list end
                {
                    reachedScanEnd = true;
                    break;
                }

                if (state == 2) // normal text
                {
                    current.Append(text, MoveToScanPosition());
                    continue;
                }

                if (state == 3) // next paragraph
                {
                    AddIfTextWasScanned(paragraphs, current);
                    var nextPosition = MoveToScanPosition();
                    current = new ParagraphAccumulator(nextPosition, IsParagraphStartPosition(nextPosition.Pos));
                    continue;
                }

                throw new HwpSelectionReadException(state);
            }

            // A malformed Automation response must never leave the UI in a CPU-bound loop.
            // The normal HWP response ends with state 0 or 1 before this guard is reached.
            if (!reachedScanEnd)
            {
                throw new HwpSelectionReadException();
            }

            AddIfTextWasScanned(paragraphs, current);
        }
        finally
        {
            if (scanStarted)
            {
                _hwp.ReleaseScan();
            }
        }

        if (paragraphs.Count == 0)
        {
            throw new NoHwpSelectionException();
        }

        // InitScan supplies exact List/Para/Pos coordinates, but some HWP builds omit a
        // leading U+0020 from its first text chunk. Use the selected-block export to restore
        // textual representation only when its paragraph boundaries match the scan result.
        var normalizedParagraphs = OverlayExportedBlockText(paragraphs, exportedBlockText);
        return new SelectionSnapshot(selectionStart, selectionEnd, normalizedParagraphs);
    }

    /// <summary>
    /// Provides support diagnostics without exposing any document text. This is intentionally
    /// limited to selection coordinates and whitespace classifications.
    /// </summary>
    public string DescribeSelectedParagraphs()
    {
        var selection = ReadSelectedParagraphs();
        var paragraphs = selection.Paragraphs.Select((paragraph, index) =>
        {
            var leadingSpaces = CountLeadingNormalSpaces(paragraph.Text);
            var firstCharacter = paragraph.Text.Length == 0
                ? "empty"
                : paragraph.Text[0] == ' '
                    ? "normal-space"
                    : paragraph.Text[0] == '\t'
                        ? "tab"
                        : "other";

            return $"#{index + 1}:start={paragraph.Start.List}/{paragraph.Start.Para}/{paragraph.Start.Pos};" +
                $"end={paragraph.End.List}/{paragraph.End.Para}/{paragraph.End.Pos};" +
                $"paragraphStart={paragraph.IncludesParagraphStart};textLength={paragraph.Text.Length};" +
                $"first={firstCharacter};leadingNormalSpaces={leadingSpaces}";
        });

        return $"selectionStart={selection.SelectionStart.List}/{selection.SelectionStart.Para}/{selection.SelectionStart.Pos};" +
            $"selectionEnd={selection.SelectionEnd.List}/{selection.SelectionEnd.Para}/{selection.SelectionEnd.Pos};" +
            string.Join("|", paragraphs);
    }

    public ParagraphApplyResult Apply(SelectedParagraph paragraph, ParagraphPlan plan, FormatterSettings settings)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(settings);

        if (!plan.ShouldConvert || plan.Level is null)
        {
            return ParagraphApplyResult.NotAttempted;
        }

        if (!paragraph.IncludesParagraphStart || !paragraph.Start.IsInSameParagraphAs(paragraph.End))
        {
            return ParagraphApplyResult.Excluded("선택영역 경계로 인해 안전하게 처리할 수 없는 문단");
        }

        if (paragraph.End.Pos < paragraph.Start.Pos + plan.LeadingSpaces)
        {
            return ParagraphApplyResult.Excluded("선택영역에 선행 공백 전체가 포함되지 않음");
        }

        try
        {
            // Keep the original indentation at the marker's left and insert after it.
            // No U+0020 character is replaced or deleted.
            var markerPosition = paragraph.Start with { Pos = paragraph.Start.Pos + plan.LeadingSpaces };
            _hwp.SetPosBySet(CreatePositionSet(markerPosition));
            InsertText(plan.ReplacementText);

            var sizeDelta = plan.ReplacementText.Length;
            var formattedEnd = paragraph.End with { Pos = paragraph.End.Pos + sizeDelta };
            if (!SelectText(paragraph.Start, formattedEnd))
            {
                return ParagraphApplyResult.Excluded("서식 적용 범위를 설정하지 못함");
            }

            ApplyCharacterShape(settings.FontFamily, plan.Level.PointSize);

            return ParagraphApplyResult.Converted(sizeDelta);
        }
        catch (Exception exception) when (IsComRelated(exception))
        {
            return ParagraphApplyResult.Excluded("한글 Automation 오류: " + exception.GetType().Name);
        }
    }

    public bool TryRestoreSelection(SelectionSnapshot snapshot, IReadOnlyList<AppliedParagraph> applied)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(applied);

        var end = snapshot.SelectionEnd;
        foreach (var item in applied.Where(x => x.Result.Success))
        {
            if (item.Paragraph.Start.IsInSameParagraphAs(end) && item.Paragraph.Start.Pos < end.Pos)
            {
                end = end with { Pos = end.Pos + item.Result.PositionDelta };
            }
        }

        // SelectText has no List argument. It is safe only when both endpoints share one list.
        if (snapshot.SelectionStart.List != end.List)
        {
            return false;
        }

        try
        {
            return SelectText(snapshot.SelectionStart, end);
        }
        catch (Exception exception) when (IsComRelated(exception))
        {
            return false;
        }
    }

    private int GetText(out string text)
    {
        text = string.Empty;
        return Convert.ToInt32(_hwp.GetText(out text), CultureInfo.InvariantCulture);
    }

    private string? TryReadSelectedBlockText()
    {
        try
        {
            var selectedText = Convert.ToString(_hwp.GetTextFile("TEXT", "saveblock"), CultureInfo.InvariantCulture);
            return selectedText?
                .Replace("&#9702;", "◦", StringComparison.Ordinal)
                .Replace("&#x25E6;", "◦", StringComparison.Ordinal)
                .Replace("&#x25e6;", "◦", StringComparison.Ordinal);
        }
        catch (Exception exception) when (IsComRelated(exception))
        {
            return null;
        }
    }

    private HwpPosition MoveToScanPosition()
    {
        _hwp.MovePos(MoveScanPosition, 0, 0);
        dynamic position = _hwp.GetPosBySet();
        return ReadPosition(position);
    }

    private bool SelectText(HwpPosition start, HwpPosition end)
    {
        if (start.List != end.List)
        {
            return false;
        }

        _hwp.SetPosBySet(CreatePositionSet(start));
        return Convert.ToBoolean(_hwp.SelectText(start.Para, start.Pos, end.Para, end.Pos), CultureInfo.InvariantCulture);
    }

    private dynamic CreatePositionSet(HwpPosition position)
    {
        dynamic set = _hwp.CreateSet("ListParaPos");
        set.SetItem("List", position.List);
        set.SetItem("Para", position.Para);
        set.SetItem("Pos", position.Pos);
        return set;
    }

    private void InsertText(string replacementText)
    {
        dynamic action = _hwp.CreateAction("InsertText");
        dynamic parameterSet = action.CreateSet();
        action.GetDefault(parameterSet);
        parameterSet.SetItem("Text", replacementText);
        action.Execute(parameterSet);
    }

    private void ApplyCharacterShape(string fontFamily, double pointSize)
    {
        dynamic action = _hwp.CreateAction("CharShape");
        dynamic parameterSet = action.CreateSet();
        action.GetDefault(parameterSet);

        const int trueTypeFont = 1;
        foreach (var language in new[] { "Hangul", "Latin", "Hanja", "Japanese", "Other", "Symbol", "User" })
        {
            parameterSet.SetItem("FaceName" + language, fontFamily);
            parameterSet.SetItem("FontType" + language, trueTypeFont);
        }

        var hwpUnit = Convert.ToInt32(_hwp.PointToHwpUnit(pointSize), CultureInfo.InvariantCulture);
        parameterSet.SetItem("Height", hwpUnit);
        action.Execute(parameterSet);
    }

    private static HwpPosition ReadPosition(dynamic set) =>
        new(
            Convert.ToInt32(set.Item("List"), CultureInfo.InvariantCulture),
            Convert.ToInt32(set.Item("Para"), CultureInfo.InvariantCulture),
            Convert.ToInt32(set.Item("Pos"), CultureInfo.InvariantCulture));

    private static void AddIfTextWasScanned(List<SelectedParagraph> paragraphs, ParagraphAccumulator current)
    {
        if (current.HasText && current.End.IsInSameParagraphAs(current.Start))
        {
            paragraphs.Add(new SelectedParagraph(current.Start, current.End, current.Text.ToString(), current.IncludesParagraphStart));
        }
    }

    private static IReadOnlyList<SelectedParagraph> OverlayExportedBlockText(
        IReadOnlyList<SelectedParagraph> scannedParagraphs,
        string? exportedBlockText)
    {
        if (string.IsNullOrEmpty(exportedBlockText))
        {
            return scannedParagraphs;
        }

        var lines = SplitExportedBlockText(exportedBlockText);

        if (lines.Count != scannedParagraphs.Count)
        {
            return scannedParagraphs;
        }

        return scannedParagraphs
            .Zip(lines, (paragraph, text) => paragraph with { Text = text })
            .ToList();
    }

    private static IReadOnlyList<SelectedParagraph>? TryBuildSameListParagraphs(
        HwpPosition selectionStart,
        HwpPosition selectionEnd,
        string? exportedBlockText)
    {
        if (string.IsNullOrEmpty(exportedBlockText) || selectionStart.List != selectionEnd.List)
        {
            return null;
        }

        var lines = SplitExportedBlockText(exportedBlockText);
        var expectedParagraphCount = selectionEnd.Para - selectionStart.Para + 1;
        if (expectedParagraphCount < 1 || lines.Count > expectedParagraphCount)
        {
            return null;
        }

        var paragraphs = new List<SelectedParagraph>(lines.Count);
        for (var index = 0; index < lines.Count; index++)
        {
            var paragraphNumber = selectionStart.Para + index;
            var start = index == 0
                ? selectionStart
                : new HwpPosition(selectionStart.List, paragraphNumber, 0);
            // When the user includes the final paragraph mark, HWP reports the end position
            // at the beginning of the next paragraph. In that case there is one fewer exported
            // text line than Para coordinates; calculate the selected line end directly.
            var end = index == lines.Count - 1 && selectionEnd.Para == paragraphNumber
                ? selectionEnd
                : new HwpPosition(selectionStart.List, paragraphNumber, start.Pos + lines[index].Length);
            if (!start.IsInSameParagraphAs(end) || end.Pos < start.Pos)
            {
                return null;
            }

            paragraphs.Add(new SelectedParagraph(
                start,
                end,
                lines[index],
                // GetTextFile(TEXT, saveblock) is limited to the user's block. For this
                // same-list path each line begins exactly at the selected character, so any
                // leading U+0020 is safe to replace without reaching outside the selection.
                // HWP's Pos value is not a reliable paragraph-origin indicator (it can be 16).
                IncludesParagraphStart: true));
        }

        return paragraphs;
    }

    private static List<string> SplitExportedBlockText(string exportedBlockText)
    {
        var lines = exportedBlockText
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .ToList();

        // HWP may include a final paragraph delimiter when a whole final line is selected.
        if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    private static int CountLeadingNormalSpaces(string text)
    {
        var count = 0;
        while (count < text.Length && text[count] == ' ')
        {
            count++;
        }

        return count;
    }

    // HWP 2024 reports the first editable character as Pos=1 in ordinary body text;
    // older builds can report Pos=0. Both refer to the paragraph's actual beginning.
    private static bool IsParagraphStartPosition(int position) => position is 0 or 1;

    private static bool IsComRelated(Exception exception) =>
        exception is System.Runtime.InteropServices.COMException
        or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException;

    private sealed class ParagraphAccumulator
    {
        public ParagraphAccumulator(HwpPosition start, bool includesParagraphStart)
        {
            Start = start;
            End = start;
            IncludesParagraphStart = includesParagraphStart;
        }

        public HwpPosition Start { get; }

        public HwpPosition End { get; private set; }

        public bool IncludesParagraphStart { get; }

        public System.Text.StringBuilder Text { get; } = new();

        public bool HasText => Text.Length > 0;

        public void Append(string value, HwpPosition end)
        {
            Text.Append(value);
            End = end;
        }
    }
}

internal sealed record ParagraphApplyResult(bool Success, int PositionDelta, string? Reason)
{
    public static ParagraphApplyResult NotAttempted { get; } = new(false, 0, null);

    public static ParagraphApplyResult Converted(int delta) => new(true, delta, null);

    public static ParagraphApplyResult Excluded(string reason) => new(false, 0, reason);
}

internal sealed record AppliedParagraph(SelectedParagraph Paragraph, ParagraphApplyResult Result);
