using System.Text.RegularExpressions;

namespace Woord.Macros;

/// <summary>The macros of the user: one .csx file each, in a folder beside the settings.</summary>
public static partial class MacroFiles
{
    const string Extension = ".csx";

    public static string Folder => Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "Macros");

    public static string PathOf(string name) => Path.Combine(Folder, name + Extension);

    public static string[] Names() => !Directory.Exists(Folder) ? [] :
        [.. Directory.GetFiles(Folder, "*" + Extension).Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>What is wrong with the name of a macro, in words for the user.</summary>
    public static string? Problem(string name) =>
        string.IsNullOrWhiteSpace(name) ? "Give the macro a name."
        : name.Length > 100 ? "The name is too long."
        : name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "A name cannot contain \\ / : * ? \" < > or |."
        : name != name.Trim(' ', '.') ? "A name cannot start or end with a space or a dot."
        : Reserved().IsMatch(name) ? "Windows keeps that name for itself."
        : null;

    /// <summary>The code, or null when there is no such macro.</summary>
    public static string? Read(string name)
    {
        try { return File.ReadAllText(PathOf(name)); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    public static void Save(string name, string code)
    {
        if (Problem(name) is { } problem) throw new ArgumentException(problem);
        Directory.CreateDirectory(Folder);
        // Write beside it and swap, so that a crash halfway never leaves half a macro.
        var temporary = Path.Combine(Folder, $"~{Guid.NewGuid():n}.tmp");
        try
        {
            File.WriteAllText(temporary, code);
            File.Move(temporary, PathOf(name), overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\..*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Reserved();
}
