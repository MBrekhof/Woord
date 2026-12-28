using System.Text.Json;
using System.Text.Json.Serialization;
using Woord.Ai;
using Woord.MailMerge;

namespace Woord;

/// <summary>
/// Everything Woord remembers, as readable JSON in %APPDATA%\Woord\settings.json. Connection strings, passwords and API keys are
/// stored as typed: the file belongs to the Windows user.
/// </summary>
public sealed class AppSettings
{
    public string Skin { get; set; } = "";
    public string SkinPalette { get; set; } = "";

    public List<MergeSource> DataSources { get; set; } = [];
    /// <summary>The name of the source that was used last.</summary>
    public string ActiveDataSource { get; set; } = "";
    /// <summary>The only source, from before there was a list. Still read, never written.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public MergeSource? MergeSource { get; set; }
    public string MergeFilePattern { get; set; } = "";

    public List<AiProfile> AiProfiles { get; set; } = [];
    /// <summary>The name of the profile in use.</summary>
    public string ActiveAiProfile { get; set; } = "";

    [JsonIgnore] public AiProfile? AiProfile => AiProfiles.Find(p => p.Name == ActiveAiProfile) ?? AiProfiles.FirstOrDefault();

    /// <summary>The chat makes its changes as tracked changes.</summary>
    public bool TrackAiEdits { get; set; }

    /// <summary>The model that makes pictures; null when there is none.</summary>
    public AiProfile? ImageProfile { get; set; }

    public List<McpServerSettings> McpServers { get; set; } = [];

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static string DefaultPath { get; internal set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Woord", "settings.json");

    /// <summary>What went wrong while reading, in words for the user.</summary>
    [JsonIgnore] public string? Problem { get; private init; }
    /// <summary>The file is there but was not read or copied, so saving would lose what is in it.</summary>
    [JsonIgnore] public bool Unread { get; private init; }

    /// <summary>Never throws: without its settings Woord still starts, and says so in <see cref="Problem"/>.</summary>
    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        return InTurn(() => Read(path), must: false);
    }

    static AppSettings Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            try
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(ReadPatiently(path), Json) ?? new();
                settings.TakeOver();
                return settings;
            }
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

    void TakeOver()
    {
        if (MergeSource is { IsEmpty: false } old)
        {
            DataSources.Add(old = old.Named(DataSources.Select(s => s.Name)));
            if (ActiveDataSource.Length == 0) ActiveDataSource = old.Name;
        }
        MergeSource = null;
    }

    /// <summary>A virus scanner or a backup can hold the file for a moment.</summary>
    static string ReadPatiently(string path)
    {
        for (var attempt = 1; ; attempt++)
            try { return File.ReadAllText(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 10) { Thread.Sleep(50); }
    }

    /// <summary>Changes the settings as they are on disk now, one window at a time: every window is a process of its own.</summary>
    public static AppSettings Update(Action<AppSettings> change, string? path = null) => InTurn(() =>
    {
        var settings = Load(path);
        if (settings.Unread) throw new IOException(settings.Problem);
        change(settings);
        settings.Save(path);
        return settings;
    }, must: true);

    /// <summary>One window at a time; the same thread may go in again. Without <paramref name="must"/> it goes on when the turn does not come.</summary>
    static AppSettings InTurn(Func<AppSettings> action, bool must)
    {
        Mutex? turn = null;
        var mine = false;
        try
        {
            try { mine = (turn = new Mutex(false, @"Local\Woord.Settings")).WaitOne(TimeSpan.FromSeconds(5)); }
            catch (AbandonedMutexException) { mine = true; } // that window is gone, and Save never leaves half a file
            catch (UnauthorizedAccessException) when (!must) { } // of a Woord that runs as administrator
            if (!mine && must) throw new IOException("Another Woord window is busy with the settings.");
            return action();
        }
        finally
        {
            if (mine) turn!.ReleaseMutex();
            turn?.Dispose();
        }
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Write beside it and swap, so that a crash halfway never leaves half a file.
        try
        {
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(this, Json));
            for (var attempt = 1; ; attempt++)
                try { File.Move(path + ".new", path, overwrite: true); return; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 10) { Thread.Sleep(50); }
        }
        catch
        {
            File.Delete(path + ".new"); // it holds the keys as well
            throw;
        }
    }
}
