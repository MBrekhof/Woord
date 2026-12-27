namespace Woord;

/// <summary>
/// Writes a file so that the old one stays until the new one is whole. The controls of DevExpress empty the file first and then
/// write, so a full disk or a lost connection would cost the user both.
/// </summary>
public static class SafeFile
{
    /// <summary>The stream is not a FileStream: DevExpress would take the temporary name for the title of a PDF.</summary>
    public static void Write(string path, Action<Stream> write, bool overwrite = true)
    {
        path = Path.GetFullPath(path);
        if (new FileInfo(path).LinkTarget != null) path = File.ResolveLinkTarget(path, returnFinalTarget: true)!.FullName; // or the link would become a file
        var exists = File.Exists(path);
        if (exists && !overwrite) throw new IOException($"{path} already exists.");
        if (exists && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly)) throw new UnauthorizedAccessException($"{path} is read-only.");

        var folder = Path.GetDirectoryName(path)!;
        FileStream file;
        try { file = Create(folder); }
        catch (UnauthorizedAccessException) when (exists) { file = Create(Path.GetTempPath()); } // the file itself may still allow it
        catch (UnauthorizedAccessException e) { throw new UnauthorizedAccessException($"Woord is not allowed to write in {folder}.", e); }

        var keep = false;
        try
        {
            using (file)
            {
                var stream = new BufferedStream(file);
                write(stream);
                stream.Flush();
                file.Flush(flushToDisk: true);
            }
            if (!exists) File.Move(file.Name, path, overwrite);
            else
                try { File.Replace(file.Name, path, null, ignoreMetadataErrors: true); } // keeps the permissions and the creation time
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    CopyInto(path, file.Name, out keep);
                    keep = false; // only here, because closing the file can fail too
                }
        }
        catch (Exception e) when (keep)
        {
            throw new IOException($"{e.Message}\n\n{path} may be damaged now. What you saved is in {file.Name}.", e);
        }
        finally
        {
            if (!keep)
                try { File.Delete(file.Name); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // must not hide what really went wrong
        }
    }

    /// <summary>A short name: a long one for the target may only just fit.</summary>
    static FileStream Create(string folder) =>
        new(Path.Combine(folder, $"~{Guid.NewGuid():n}"[..9] + ".tmp"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);

    /// <summary>
    /// For a file that cannot be replaced, because someone has it open or the folder does not allow it. It is opened without emptying
    /// it, so a refusal changes nothing. From then on the temporary file is the only whole one, until this returns.
    /// </summary>
    static void CopyInto(string path, string temporary, out bool keep)
    {
        keep = !File.Exists(path); // a replace that breaks off can leave nothing in its place
        using var from = File.OpenRead(temporary);
        using var to = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
        keep = true;
        from.CopyTo(to);
        to.SetLength(from.Length);
        to.Flush(flushToDisk: true);
    }
}
