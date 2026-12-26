namespace Woord.Macros;

/// <summary>
/// The document as it was just before a macro. A macro in an endless loop can only be stopped by ending Woord, and this is
/// what is left then. The file is held open for as long as its window lives, so a copy that nobody holds was left behind.
/// </summary>
public sealed class RecoveryCopy : IDisposable
{
    const string Extension = ".docx", Unfinished = ".part";

    readonly FileStream file;

    RecoveryCopy(FileStream file, string path) => (this.file, FileName) = (file, path);

    /// <summary>The stream has a name too, but that stays the same when the file is renamed.</summary>
    public string FileName { get; }

    public static string Folder => Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "Recovery");

    /// <summary>The name of the document, without the unique part that is added to the file.</summary>
    public string Title => Path.GetFileNameWithoutExtension(FileName) is var name && name.LastIndexOf('~') is > 0 and var at ? name[..at] : name;
    public DateTime Time => File.GetLastWriteTime(FileName);

    public static RecoveryCopy Create(byte[] docx, string title)
    {
        Directory.CreateDirectory(Folder);
        title = new string([.. title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)]);
        if (title.Length > 80) title = title[..80];
        var path = Path.Combine(Folder, $"{title}~{Guid.NewGuid():n}");
        // Under another name until it is whole and on the disk: a kill halfway must not leave half a document to open. It stays
        // open while it is renamed, so there is no moment in which another window could take it for an abandoned one.
        var part = new FileStream(path + Unfinished, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Delete);
        try
        {
            part.Write(docx);
            part.Flush(flushToDisk: true);
            File.Move(path + Unfinished, path + Extension);
            return new(part, path + Extension);
        }
        catch
        {
            new RecoveryCopy(part, path + Unfinished).Delete();
            throw;
        }
    }

    /// <summary>The copies that a window left behind when it was killed, the newest first.</summary>
    public static string[] Abandoned()
    {
        if (!Directory.Exists(Folder)) return [];
        var found = new List<(string Path, DateTime Time)>();
        foreach (var path in Directory.GetFiles(Folder))
        {
            using var copy = Claim(path);
            if (copy == null) continue; // of a window that is still there
            if (copy.file.Length == 0 || !path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) copy.Delete();
            else found.Add((path, copy.Time));
        }
        return [.. found.OrderByDescending(f => f.Time).Select(f => f.Path)];
    }

    /// <summary>Null when the copy is gone, or belongs to another window.</summary>
    public static RecoveryCopy? Claim(string path)
    {
        try { return new(new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Delete), path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public byte[] Read()
    {
        var bytes = new byte[file.Length];
        file.Position = 0;
        file.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>The copy is no longer needed. When the file cannot be deleted, it is empty, and an empty one is never offered.</summary>
    public void Delete()
    {
        try
        {
            file.SetLength(0);
            File.Delete(FileName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        file.Dispose();
    }

    /// <summary>Lets go of the copy and leaves the file, for another window or for the next time.</summary>
    public void Dispose() => file.Dispose();
}
