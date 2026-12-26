using System.Data;
using System.Text.RegularExpressions;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;

namespace Woord.MailMerge;

/// <summary>Produces the merged documents from a template (a docx with merge fields) and the records.</summary>
public static partial class MergeOutput
{
    /// <summary>All records in one file, each starting on a new page. The extension decides the format.</summary>
    public static void OneFile(byte[] template, DataTable records, string path, IProgress<int>? progress = null, CancellationToken cancellation = default)
    {
        using var merged = Merge(template, records, 0, records.Rows.Count - 1, progress, cancellation);
        cancellation.ThrowIfCancellationRequested();
        Save(merged, path, overwrite: true, cancellation);
    }

    /// <summary>One file per record. Returns how many were written; existing files are never replaced.</summary>
    public static int FilePerRecord(byte[] template, DataTable records, string folder, string pattern, string extension,
        IProgress<int>? progress = null, CancellationToken cancellation = default)
    {
        for (var i = 0; i < records.Rows.Count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            using var merged = Merge(template, records, i, i);
            Save(merged, FreePath(folder, FileName(pattern, records.Rows[i], i), extension), overwrite: false, cancellation);
            progress?.Report(i + 1);
        }
        return records.Rows.Count;
    }

    static RichEditDocumentServer Merge(byte[] template, DataTable records, int first, int last, IProgress<int>? progress = null,
        CancellationToken cancellation = default)
    {
        using var source = new RichEditDocumentServer();
        source.MailMergeRecordStarted += (_, e) => e.Cancel = cancellation.IsCancellationRequested;
        source.MailMergeRecordFinished += (_, e) => progress?.Report(e.RecordIndex + 1);
        source.Options.Fields.UseCurrentCultureDateTimeFormat = true; // otherwise dates come out the American way
        source.LoadDocument(template, DocumentFormat.OpenXml);
        var options = source.Document.CreateMailMergeOptions();
        options.DataSource = records;
        options.FirstRecordIndex = first;
        options.LastRecordIndex = last;
        options.MergeMode = MergeMode.NewSection;
        options.HeaderFooterLinkToPrevious = false; // or every letter gets the header and footer of the first one
        options.NumberedListRestart = MailMergeNumberingRestart.Always;
        var result = new RichEditDocumentServer();
        try
        {
            source.Document.MailMerge(options, result.Document);
            FixSections(source.Document.Sections, result.Document.Sections);
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    /// <summary>The merge shifts the way sections start by one (DevExpress ticket T1232813) and lets page numbers run on.</summary>
    static void FixSections(SectionCollection template, SectionCollection merged)
    {
        for (var i = 0; i < merged.Count; i++)
        {
            var original = template[i % template.Count];
            merged[i].StartType = original.StartType;
            if (i % template.Count != 0) continue;
            if (original.StartType == SectionStartType.Continuous) merged[i].StartType = SectionStartType.NextPage;
            merged[i].PageNumbering.FirstPageNumber = original.PageNumbering.ContinueNumbering ? 1 : original.PageNumbering.FirstPageNumber;
            merged[i].PageNumbering.ContinueNumbering = false;
        }
    }

    /// <summary>Writes beside the target first: the export cannot be interrupted, but a cancelled one leaves nothing behind.</summary>
    internal static void Save(RichEditDocumentServer document, string path, bool overwrite, CancellationToken cancellation)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $"~{Guid.NewGuid():n}"[..9] + ".tmp"); // short: a long name for the target may only just fit
        try
        {
            if (Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase)) document.ExportToPdf(temporary);
            else document.SaveDocument(temporary, DocumentFormat.OpenXml);
            cancellation.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // must not hide what really went wrong
        }
    }

    /// <summary>Fills {Column} in the pattern. The values are data, so nothing in them can lead out of the folder.</summary>
    internal static string FileName(string pattern, DataRow row, int index)
    {
        var name = Placeholder().Replace(pattern, m =>
            m.Groups[1].Value is var column && row.Table.Columns.Contains(column) ? Text(row[column]) : m.Value);
        name = new string([.. name.Select(c => c < ' ' || Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)]);
        if (name.Length > 120) name = name[..120];
        name = name.Trim(' ', '.'); // Windows drops these silently
        if (name.Length == 0) name = $"Record {index + 1}";
        return Reserved().IsMatch(name) ? "_" + name : name;
    }

    static string Text(object value) =>
        value is DateTime date ? date.ToString(date.TimeOfDay == default ? "yyyy-MM-dd" : "yyyy-MM-dd HH.mm") : $"{value}";

    static string FreePath(string folder, string name, string extension)
    {
        var path = Path.Combine(folder, name + extension);
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"{name} ({n}){extension}");
        return path;
    }

    [GeneratedRegex(@"\{([^{}]+)\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\..*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Reserved();
}
