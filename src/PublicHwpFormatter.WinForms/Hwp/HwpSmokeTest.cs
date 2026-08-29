using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using PublicHwpFormatter.Core.Automation;
using PublicHwpFormatter.Core.Formatting;

namespace PublicHwpFormatter.WinForms.Hwp;

/// <summary>
/// Exercises the same read/plan/apply path against an isolated unsaved HWP document.
/// It refuses to run while a user-owned HWP process exists, and it never opens or saves a file.
/// </summary>
internal static class HwpSmokeTest
{
    private const string InputText = "   \r\n가가가가\r\n 나나나나\r\n  다다다다\r\n   라라라라\r\n가가가가\r\n 나나나나\r\n   ";
    private static readonly string[] ExpectedLines =
    [
        "   ",
        "가가가가",
        " □ 나나나나",
        "  ◦ 다다다다",
        "   - 라라라라",
        "가가가가",
        " □ 나나나나",
        "   ",
    ];
    private static readonly ParagraphDisposition[] ExpectedRerunDispositions =
    [
        ParagraphDisposition.EmptyOrWhitespace,
        ParagraphDisposition.NoLeadingSpace,
        ParagraphDisposition.AlreadyFormatted,
        ParagraphDisposition.AlreadyFormatted,
        ParagraphDisposition.AlreadyFormatted,
        ParagraphDisposition.NoLeadingSpace,
        ParagraphDisposition.AlreadyFormatted,
        ParagraphDisposition.EmptyOrWhitespace,
    ];
    private static readonly string[] ExpectedLinesWithZeroRule =
    [
        "   ",
        "□ 가가가가",
        " □ 나나나나",
        "  ◦ 다다다다",
        "   - 라라라라",
        "□ 가가가가",
        " □ 나나나나",
        "   ",
    ];
    private static readonly ParagraphDisposition[] ExpectedDispositionsWithZeroRule =
    [
        ParagraphDisposition.EmptyOrWhitespace,
        ParagraphDisposition.AlreadyFormatted,
        ParagraphDisposition.AlreadyFormatted,
        ParagraphDisposition.AlreadyFormatted,
        ParagraphDisposition.AlreadyFormatted,
        ParagraphDisposition.AlreadyFormatted,
        ParagraphDisposition.AlreadyFormatted,
        ParagraphDisposition.EmptyOrWhitespace,
    ];

    public static string Run()
    {
        object? automationObject = null;
        var ownsAutomationServer = false;
        try
        {
            var existingProcessIds = GetHwpProcessIds();
            var automationType = Type.GetTypeFromProgID("HWPFrame.HwpObject", throwOnError: true)
                ?? throw new InvalidOperationException("hwp_progid_not_registered");
            automationObject = Activator.CreateInstance(automationType)
                ?? throw new InvalidOperationException("hwp_instance_creation_failed");
            ownsAutomationServer = WaitForNewHwpProcess(existingProcessIds);
            if (!ownsAutomationServer)
            {
                throw new InvalidOperationException("isolated_hwp_process_not_created");
            }

            dynamic hwp = automationObject;

            hwp.XHwpDocuments.Add(false);
            hwp.XHwpWindows.Item(0).Visible = false;
            InsertText(hwp, InputText);
            hwp.Run("SelectAll");

            var session = new HwpAutomationSession(automationObject);
            var settings = new FormatterSettings();
            var selection = session.ReadSelectedParagraphs();
            var applied = new List<AppliedParagraph>();
            var plans = new List<ParagraphPlan>();
            foreach (var paragraph in selection.Paragraphs.Reverse())
            {
                var plan = paragraph.IncludesParagraphStart
                    ? ParagraphFormatter.Plan(paragraph.Text, settings)
                    : new ParagraphPlan(ParagraphDisposition.NoMatchingRule, 0, null, string.Empty);
                plans.Add(plan);
                applied.Add(new AppliedParagraph(paragraph, session.Apply(paragraph, plan, settings)));
            }

            session.TryRestoreSelection(selection, applied);
            var converted = applied.Count(item => item.Result.Success);
            var exportedText = Convert.ToString((object)hwp.GetTextFile("TEXT", "saveblock"));
            var actualLines = NormalizeLines(exportedText);
            var reread = session.ReadSelectedParagraphs();
            var rerunDispositions = reread.Paragraphs
                .Select(paragraph => ParagraphFormatter.Plan(paragraph.Text, settings).Disposition)
                .ToList();

            if (selection.Paragraphs.Count != 8 || converted != 4 || !actualLines.SequenceEqual(ExpectedLines)
                || !rerunDispositions.SequenceEqual(ExpectedRerunDispositions))
            {
                throw new InvalidOperationException(
                    $"unexpected_result;paragraphs={selection.Paragraphs.Count};converted={converted};" +
                    $"lines={string.Join(",", actualLines.Select(line => line.Length.ToString(CultureInfo.InvariantCulture)))};" +
                    $"codes={string.Join("/", actualLines.Select(ToCodePoints))};" +
                    $"rerun={string.Join(",", rerunDispositions)};" +
                    DescribeSelection(selection, applied, plans));
            }

            // A user may change a row in 설정 from 1 to 0. Verify that the saved 0-space
            // rule is applied by the real HWP insertion path, not only by the pure rule engine.
            var settingsWithZeroRule = new FormatterSettings();
            settingsWithZeroRule.Levels[0].LeadingSpaces = 0;
            settingsWithZeroRule.Validate();
            var zeroRuleSelection = session.ReadSelectedParagraphs();
            var zeroRuleApplied = new List<AppliedParagraph>();
            foreach (var paragraph in zeroRuleSelection.Paragraphs.Reverse())
            {
                var plan = paragraph.IncludesParagraphStart
                    ? ParagraphFormatter.Plan(paragraph.Text, settingsWithZeroRule)
                    : new ParagraphPlan(ParagraphDisposition.NoMatchingRule, 0, null, string.Empty);
                zeroRuleApplied.Add(new AppliedParagraph(paragraph, session.Apply(paragraph, plan, settingsWithZeroRule)));
            }

            session.TryRestoreSelection(zeroRuleSelection, zeroRuleApplied);
            var zeroRuleConverted = zeroRuleApplied.Count(item => item.Result.Success);
            var zeroRuleLines = NormalizeLines(Convert.ToString((object)hwp.GetTextFile("TEXT", "saveblock")));
            var zeroRuleDispositions = session.ReadSelectedParagraphs().Paragraphs
                .Select(paragraph => ParagraphFormatter.Plan(paragraph.Text, settingsWithZeroRule).Disposition)
                .ToList();

            if (zeroRuleConverted != 2 || !zeroRuleLines.SequenceEqual(ExpectedLinesWithZeroRule)
                || !zeroRuleDispositions.SequenceEqual(ExpectedDispositionsWithZeroRule))
            {
                throw new InvalidOperationException(
                    $"zero_rule_unexpected;converted={zeroRuleConverted};" +
                    $"codes={string.Join("/", zeroRuleLines.Select(ToCodePoints))};" +
                    $"rerun={string.Join(",", zeroRuleDispositions)}");
            }

            return "hwp_smoke_test_passed;paragraphs=8;default_converted=4;zero_rule_converted=2;markers=0,1,2,3;blank_excluded=2;rerun=verified";
        }
        finally
        {
            if (automationObject is not null)
            {
                try
                {
                    if (ownsAutomationServer)
                    {
                        ((dynamic)automationObject).Quit();
                    }
                }
                catch (COMException)
                {
                    // The test result is already known; shutdown failure must not affect user documents.
                }
                finally
                {
                    Marshal.FinalReleaseComObject(automationObject);
                }
            }
        }
    }

    private static IReadOnlyList<string> NormalizeLines(string? value)
    {
        var lines = (value ?? string.Empty)
            .Replace("&#9702;", "◦", StringComparison.Ordinal)
            .Replace("&#x25E6;", "◦", StringComparison.Ordinal)
            .Replace("&#x25e6;", "◦", StringComparison.Ordinal)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .ToList();

        if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    private static string DescribeSelection(
        SelectionSnapshot selection,
        IReadOnlyList<AppliedParagraph> applied,
        IReadOnlyList<ParagraphPlan> plans)
    {
        var positions = string.Join(",", selection.Paragraphs.Select(paragraph =>
            $"{paragraph.Start.Pos}-{paragraph.End.Pos}-{paragraph.IncludesParagraphStart}-{paragraph.Text.Length}"));
        var outcomes = string.Join(",", applied.Select((item, index) =>
            $"{plans[index].Disposition}-{item.Result.Success}-{item.Result.Reason ?? "none"}"));
        return $"selection={selection.SelectionStart.Pos}-{selection.SelectionEnd.Pos};parts={positions};outcomes={outcomes}";
    }

    private static string ToCodePoints(string text) => string.Join(",", text.Select(character => ((int)character).ToString("X4", CultureInfo.InvariantCulture)));

    private static void InsertText(dynamic hwp, string text)
    {
        dynamic action = hwp.CreateAction("InsertText");
        dynamic parameterSet = action.CreateSet();
        action.GetDefault(parameterSet);
        parameterSet.SetItem("Text", text);
        action.Execute(parameterSet);
    }

    private static HashSet<int> GetHwpProcessIds() =>
        Process.GetProcesses()
            .Where(process => string.Equals(process.ProcessName, "Hwp", StringComparison.OrdinalIgnoreCase))
            .Select(process => process.Id)
            .ToHashSet();

    private static bool WaitForNewHwpProcess(IReadOnlySet<int> existingProcessIds)
    {
        for (var attempt = 0; attempt < 30; attempt++)
        {
            if (GetHwpProcessIds().Any(processId => !existingProcessIds.Contains(processId)))
            {
                return true;
            }

            Thread.Sleep(100);
        }

        return false;
    }
}
