using System.Text.Json;
using System.Text.Json.Serialization;
using Woord.Ai;
using Woord.MailMerge;

namespace Woord;

/// <summary>
/// Everything Woord remembers, as readable JSON in %APPDATA%\Woord\settings.json. Connection strings and API keys are
/// stored as typed: the file belongs to the Windows user.
/// </summary>
public sealed class AppSettings
{
    public string Skin { get; set; } = "";
    public string SkinPalette { get; set; } = "";

    public MergeSource MergeSource { get; set; } = new();
    public string MergeFilePattern { get; set; } = "";

    public List<AiProfile> AiProfiles { get; set; } = [];
    /// <summary>The name of the profile in use.</summary>
    public string ActiveAiProfile { get; set; } = "";

    [JsonIgnore] public AiProfile? AiProfile => AiProfiles.Find(p => p.Name == ActiveAiProfile) ?? AiProfiles.FirstOrDefault();

    public List<McpServerSettings> McpServers { get; set; } = [];

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Woord", "settings.json");

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path)) return new();
        try { return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json) ?? new(); }
        catch (JsonException)
        {
            // Keep what the user had: the next Save would overwrite it.
            File.Copy(path, path + ".damaged", overwrite: true);
            return new();
        }
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Write beside it and swap, so that a crash halfway never leaves half a file.
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(this, Json));
        File.Move(path + ".new", path, overwrite: true);
    }
}
