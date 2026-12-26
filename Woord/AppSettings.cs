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

    public static string DefaultPath { get; internal set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Woord", "settings.json");

    /// <summary>What went wrong while reading, in words for the user.</summary>
    [JsonIgnore] public string? Problem { get; private init; }
    /// <summary>The file is there but was not read or copied, so saving would lose what is in it.</summary>
    [JsonIgnore] bool Unread { get; init; }

    /// <summary>Never throws: without its settings Woord still starts, and says so in <see cref="Problem"/>.</summary>
    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (!File.Exists(path)) return new();
            try { return JsonSerializer.Deserialize<AppSettings>(ReadPatiently(path), Json) ?? new(); }
            catch (JsonException)
            {
                // Keep what the user had: the next Save would overwrite it.
                File.Copy(path, path + ".damaged", overwrite: true);
                return new() { Problem = $"The settings were damaged and start again from nothing. The old ones are in {path}.damaged" };
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new() { Unread = true, Problem = $"The settings could not be read. {e.Message}" };
        }
    }

    /// <summary>Another window, or a virus scanner, can hold the file for a moment.</summary>
    static string ReadPatiently(string path)
    {
        for (var attempt = 1; ; attempt++)
            try { return File.ReadAllText(path); }
            catch (IOException) when (attempt < 10) { Thread.Sleep(50); }
    }

    /// <summary>Changes the settings as they are on disk now, one window at a time: every window is a process of its own.</summary>
    public static AppSettings Update(Action<AppSettings> change, string? path = null)
    {
        using var turn = new Mutex(false, @"Local\Woord.Settings");
        try { if (!turn.WaitOne(TimeSpan.FromSeconds(5))) throw new IOException("Another Woord window is busy with the settings."); }
        catch (AbandonedMutexException) { } // that window is gone, and Save never leaves half a file
        try
        {
            var settings = Load(path);
            if (settings.Unread) throw new IOException(settings.Problem);
            change(settings);
            settings.Save(path);
            return settings;
        }
        finally { turn.ReleaseMutex(); }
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
