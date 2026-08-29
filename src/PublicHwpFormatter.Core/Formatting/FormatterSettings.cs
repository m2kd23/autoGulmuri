namespace PublicHwpFormatter.Core.Formatting;

/// <summary>Local, user-editable conversion policy. No document data is stored here.</summary>
public sealed class FormatterSettings
{
    public const string DefaultFontFamily = "휴먼명조";

    public string FontFamily { get; set; } = DefaultFontFamily;

    /// <summary>Whether the small conversion palette stays above other desktop windows.</summary>
    public bool AlwaysOnTop { get; set; }

    public List<FormatLevel> Levels { get; set; } =
    [
        new() { LeadingSpaces = 1, Marker = "□", PointSize = 15 },
        new() { LeadingSpaces = 2, Marker = "◦", PointSize = 14 },
        new() { LeadingSpaces = 3, Marker = "-", PointSize = 13 },
    ];

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(FontFamily))
        {
            throw new InvalidOperationException("글꼴 이름은 비워 둘 수 없습니다.");
        }

        if (Levels.Count == 0)
        {
            throw new InvalidOperationException("변환 규칙을 하나 이상 설정해야 합니다.");
        }

        var seen = new HashSet<int>();
        foreach (var level in Levels)
        {
            if (level.LeadingSpaces < 0)
            {
                throw new InvalidOperationException("선행 공백 수는 0 이상이어야 합니다.");
            }

            if (!seen.Add(level.LeadingSpaces))
            {
                throw new InvalidOperationException("같은 선행 공백 수의 규칙이 중복되었습니다.");
            }

            if (string.IsNullOrWhiteSpace(level.Marker) || level.Marker.Contains('\r') || level.Marker.Contains('\n'))
            {
                throw new InvalidOperationException("기호는 비어 있거나 줄바꿈을 포함할 수 없습니다.");
            }

            if (level.PointSize is < 1 or > 409.6)
            {
                throw new InvalidOperationException("글자 크기는 1pt에서 409.6pt 사이여야 합니다.");
            }
        }
    }

    public FormatLevel? FindLevel(int leadingSpaces) =>
        Levels.SingleOrDefault(x => x.LeadingSpaces == leadingSpaces);
}

public sealed class FormatLevel
{
    public int LeadingSpaces { get; set; }

    public string Marker { get; set; } = string.Empty;

    public double PointSize { get; set; }
}
