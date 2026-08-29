using System.Text;

namespace PublicHwpFormatter.WinForms.Logging;

/// <summary>Operational log intentionally limited to counters and error class names.</summary>
internal sealed class SafeAuditLogger
{
    private readonly string _logPath;

    public SafeAuditLogger()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PublicHwpFormatter",
            "logs");
        _logPath = Path.Combine(directory, "activity.log");
    }

    public void Write(string eventName, string detail)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_logPath)!);
            var line = $"{DateTimeOffset.Now:O}\t{eventName}\t{detail.Replace('\r', ' ').Replace('\n', ' ')}{Environment.NewLine}";
            File.AppendAllText(_logPath, line, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (IOException)
        {
            // Logging must never block formatting, particularly on locked-down PCs.
        }
        catch (UnauthorizedAccessException)
        {
            // Logging must never request elevated rights.
        }
    }
}
