using PublicHwpFormatter.Core.Configuration;
using PublicHwpFormatter.Core.Formatting;

var tests = new (string Name, Action Execute)[]
{
    ("공백 1개 왼쪽 유지 후 □ 삽입", () => AssertPlan(" 문장1", ParagraphDisposition.Convert, "□ ", 1, 15)),
    ("공백 2개 왼쪽 유지 후 ◦ 삽입", () => AssertPlan("  문장2", ParagraphDisposition.Convert, "◦ ", 2, 14)),
    ("공백 3개 왼쪽 유지 후 -와 공백 삽입", () => AssertPlan("   문장3", ParagraphDisposition.Convert, "- ", 3, 13)),
    ("여러 문단은 각각 독립 판정", TestMultipleParagraphs),
    ("이미 변환된 기호는 중복하지 않음", TestAlreadyFormatted),
    ("0개 공백은 변경하지 않음", () => AssertPlan("문장", ParagraphDisposition.NoLeadingSpace, "", 0, null)),
    ("설정한 공백 0개 규칙을 적용", TestZeroLeadingSpaceRule),
    ("4개 공백은 제외", () => AssertPlan("    문장", ParagraphDisposition.TooManyLeadingSpaces, "", 4, null)),
    ("공백만 있는 문단은 제외", () => AssertPlan("   ", ParagraphDisposition.EmptyOrWhitespace, "", 0, null)),
    ("탭은 일반 공백과 구별", () => AssertPlan("\t문장", ParagraphDisposition.NoLeadingSpace, "", 0, null)),
    ("공백과 탭 혼합은 제외", () => AssertPlan("  \t문장", ParagraphDisposition.LeadingTab, "", 2, null)),
    ("설정 JSON 왕복", TestSettingsRoundTrip),
    ("중복 공백 규칙은 거부", TestDuplicateRuleRejected),
};

var failures = new List<string>();
foreach (var (name, execute) in tests)
{
    try
    {
        execute();
        Console.WriteLine("PASS " + name);
    }
    catch (Exception exception)
    {
        failures.Add(name + ": " + exception.Message);
        Console.Error.WriteLine("FAIL " + name + " - " + exception.Message);
    }
}

return failures.Count == 0 ? 0 : 1;

static void AssertPlan(string input, ParagraphDisposition disposition, string replacement, int spaces, double? size)
{
    var plan = ParagraphFormatter.Plan(input, new FormatterSettings());
    AssertEqual(disposition, plan.Disposition);
    AssertEqual(replacement, plan.ReplacementText);
    AssertEqual(spaces, plan.LeadingSpaces);
    if (size is not null)
    {
        AssertEqual(size.Value, plan.Level?.PointSize ?? -1);
    }
}

static void TestMultipleParagraphs()
{
    var lines = new[] { " 공공데이터 관리체계 강화", "  데이터 품질관리 추진", "   데이터 오류 점검", "  데이터 활용 확대", "   활용과제 발굴" };
    var expected = new[] { "□ ", "◦ ", "- ", "◦ ", "- " };
    for (var index = 0; index < lines.Length; index++)
    {
        var plan = ParagraphFormatter.Plan(lines[index], new FormatterSettings());
        AssertEqual(ParagraphDisposition.Convert, plan.Disposition);
        AssertEqual(expected[index], plan.ReplacementText);
    }
}

static void TestAlreadyFormatted()
{
    foreach (var value in new[] { " □ 내용", "  ◦ 내용", "   - 내용", "  ○ 내용" })
    {
        AssertPlan(value, ParagraphDisposition.AlreadyFormatted, "", 0, null);
    }
}

static void TestZeroLeadingSpaceRule()
{
    var settings = new FormatterSettings();
    settings.Levels[0].LeadingSpaces = 0;
    settings.Validate();

    var plan = ParagraphFormatter.Plan("문장", settings);
    AssertEqual(ParagraphDisposition.Convert, plan.Disposition);
    AssertEqual("□ ", plan.ReplacementText);
    AssertEqual(0, plan.LeadingSpaces);
    AssertEqual(15D, plan.Level?.PointSize ?? -1D);
    AssertEqual(ParagraphDisposition.AlreadyFormatted, ParagraphFormatter.Plan("□ 문장", settings).Disposition);
}

static void TestSettingsRoundTrip()
{
    var fileName = Path.Combine(Path.GetTempPath(), "PublicHwpFormatter-tests-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        var store = new SettingsStore(fileName);
        var expected = new FormatterSettings { FontFamily = "테스트글꼴", AlwaysOnTop = true };
        expected.Levels[2].Marker = "·";
        store.Save(expected);
        var actual = store.Load();
        AssertEqual("테스트글꼴", actual.FontFamily);
        AssertEqual(true, actual.AlwaysOnTop);
        AssertEqual("·", actual.Levels[2].Marker);
    }
    finally
    {
        if (File.Exists(fileName))
        {
            File.Delete(fileName);
        }
    }
}

static void TestDuplicateRuleRejected()
{
    var settings = new FormatterSettings();
    settings.Levels.Add(new FormatLevel { LeadingSpaces = 1, Marker = "!", PointSize = 12 });
    var threw = false;
    try
    {
        settings.Validate();
    }
    catch (InvalidOperationException)
    {
        threw = true;
    }

    if (!threw)
    {
        throw new InvalidOperationException("중복 규칙이 허용되었습니다.");
    }
}

static void AssertEqual<T>(T expected, T actual)
    where T : notnull
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"expected={expected}, actual={actual}");
    }
}
