using System.Text.Json;
using PublicHwpFormatter.Core.Formatting;

namespace PublicHwpFormatter.Core.Configuration;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public SettingsStore(string path)
    {
        Path = path;
    }

    public string Path { get; }

    public FormatterSettings Load()
    {
        if (!File.Exists(Path))
        {
            var defaults = new FormatterSettings();
            Save(defaults);
            return defaults;
        }

        var value = JsonSerializer.Deserialize<FormatterSettings>(File.ReadAllText(Path), JsonOptions)
            ?? throw new InvalidOperationException("config.json을 읽을 수 없습니다.");
        value.Validate();
        return value;
    }

    public void Save(FormatterSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();

        var directory = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = Path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temporaryPath, Path, true);
    }
}
