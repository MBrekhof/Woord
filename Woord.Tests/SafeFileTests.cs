using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.Commands;
using DevExpress.XtraRichEdit.Internal;

namespace Woord.Tests;

/// <summary>A save that fails halfway leaves the file as it was. The workbook window is in SheetFormTests.</summary>
public sealed class SafeFileTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("woord-save").FullName;
    string Target => Path.Combine(folder, "file.txt");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    static Action<Stream> Text(string text) => stream => stream.Write(Encoding.UTF8.GetBytes(text));

    void OnlyTheTarget() => Assert.Equal([Target], Directory.GetFiles(folder));

    [Fact]
    public void Writes_a_new_file_and_replaces_an_old_one()
    {
        SafeFile.Write(Target, Text("a long first version"));
        Assert.Equal("a long first version", File.ReadAllText(Target));

        var made = new DateTime(2020, 1, 2, 3, 4, 5);
        File.SetCreationTime(Target, made);
        var everyone = new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.ReadAndExecute, AccessControlType.Allow);
        var security = new FileInfo(Target).GetAccessControl();
        security.AddAccessRule(everyone);
        new FileInfo(Target).SetAccessControl(security);

        SafeFile.Write(Target, Text("second"));
        Assert.Equal("second", File.ReadAllText(Target));
        Assert.Equal(made, File.GetCreationTime(Target));
        Assert.Contains(new FileInfo(Target).GetAccessControl().GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>(),
            r => r.IdentityReference == everyone.IdentityReference);
        OnlyTheTarget();
    }

    [Fact]
    public void What_goes_wrong_while_writing_changes_nothing()
    {
        void Halfway(Stream stream)
        {
            stream.Write(new byte[200000]);
            throw new IOException("disk full");
        }
        Assert.Throws<IOException>(() => SafeFile.Write(Target, Halfway));
        Assert.Empty(Directory.GetFiles(folder));

        File.WriteAllText(Target, "mine");
        Assert.Equal("disk full", Assert.Throws<IOException>(() => SafeFile.Write(Target, Halfway)).Message);
        Assert.Equal("mine", File.ReadAllText(Target));
        OnlyTheTarget();
    }

    [Fact]
    public void Refuses_a_read_only_file_and_one_that_may_not_be_replaced()
    {
        File.WriteAllText(Target, "mine");
        Assert.Throws<IOException>(() => SafeFile.Write(Target, _ => Assert.Fail("too late"), overwrite: false));
        File.SetAttributes(Target, FileAttributes.ReadOnly);
        try { Assert.Contains("file.txt is read-only", Assert.Throws<UnauthorizedAccessException>(() => SafeFile.Write(Target, _ => Assert.Fail("too late"))).Message); }
        finally { File.SetAttributes(Target, FileAttributes.Normal); }
        Assert.Equal("mine", File.ReadAllText(Target));
        OnlyTheTarget();
    }

    /// <summary>A file that someone has open cannot be replaced, but often it can be written to, and that worked before.</summary>
    [Fact]
    public void Writes_into_a_file_that_is_open_elsewhere()
    {
        File.WriteAllText(Target, "a long first version");
        using (new FileStream(Target, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) SafeFile.Write(Target, Text("second"));
        Assert.Equal("second", File.ReadAllText(Target));

        using (new FileStream(Target, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Contains("file.txt", Assert.Throws<IOException>(() => SafeFile.Write(Target, Text("third"))).Message);
        Assert.Equal("second", File.ReadAllText(Target));
        OnlyTheTarget();
    }

    [Fact]
    public void Says_where_the_text_is_when_writing_into_an_open_file_breaks_off()
    {
        File.WriteAllBytes(Target, new byte[300000]);
        var whole = Enumerable.Repeat((byte)7, 300000).ToArray();
        string message;
        using (var other = new FileStream(Target, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            other.Lock(200000, 1000);
            message = Assert.Throws<IOException>(() => SafeFile.Write(Target, stream => stream.Write(whole))).Message;
        }
        var left = Assert.Single(Directory.GetFiles(folder), f => f != Target);
        Assert.Contains(left, message);
        Assert.Contains("may be damaged", message);
        Assert.Equal(whole, File.ReadAllBytes(left));
    }

    [Fact]
    public void Writes_a_file_in_a_folder_that_takes_no_new_ones()
    {
        var me = WindowsIdentity.GetCurrent().User!;
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new(me, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        var info = new DirectoryInfo(folder);
        info.SetAccessControl(security);
        File.WriteAllText(Target, "mine");
        var rule = new FileSystemAccessRule(me, FileSystemRights.CreateFiles, AccessControlType.Deny);
        security.AddAccessRule(rule);
        info.SetAccessControl(security);
        try
        {
            SafeFile.Write(Target, Text("second"));
            Assert.Contains($"not allowed to write in {folder}", Assert.Throws<UnauthorizedAccessException>(() => SafeFile.Write(Path.Combine(folder, "new.txt"), Text("x"))).Message);
        }
        finally
        {
            security.RemoveAccessRule(rule);
            info.SetAccessControl(security);
        }
        Assert.Equal("second", File.ReadAllText(Target));
        OnlyTheTarget();
    }

    [Fact]
    public void A_link_stays_a_link()
    {
        var real = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "real")).FullName, "file.txt");
        File.WriteAllText(real, "mine");
        try { File.CreateSymbolicLink(Target, real); }
        catch (IOException) { return; } // Windows only allows it to an administrator or in developer mode
        SafeFile.Write(Target, Text("second"));
        Assert.Equal("second", File.ReadAllText(real));
        Assert.Equal(real, new FileInfo(Target).LinkTarget);
    }

    /// <summary>In a process of its own, because a process can have only one Form1.</summary>
    [Fact]
    public async Task The_window_saves_without_risking_the_old_file()
    {
        using var other = Process.Start(new ProcessStartInfo(Path.ChangeExtension(typeof(SafeFileTests).Assembly.Location, ".exe"), ["--save", folder]) { RedirectStandardError = true })!;
        var error = await other.StandardError.ReadToEndAsync();
        await other.WaitForExitAsync();
        Assert.True(other.ExitCode == 0, error);
    }

    /// <summary>What the test above starts.</summary>
    internal static void SaveInWindow(string folder)
    {
        var path = Path.Combine(folder, "letter.docx");
        using (var server = new RichEditDocumentServer { Text = "old" }) server.SaveDocument(path, DocumentFormat.OpenXml);
        using var form = new Form1();
        var editor = form.Controls.OfType<RichEditControl>().Single();
        var options = editor.Options.DocumentSaveOptions;
        editor.LoadDocument(path);

        // A save that fails halfway, as on a full disk: the editor would have emptied the file by then.
        void Fail(object? sender, EventArgs e) => throw new IOException("disk full");
        editor.Document.AppendText(" newer");
        editor.BeforeExport += Fail;
        Assert.Equal("disk full", Assert.Throws<IOException>(() => form.Save()).Message);
        Assert.Throws<IOException>(() => form.SaveTo(Path.Combine(folder, "other.rtf"), DocumentFormat.Rtf, saveAs: true));
        editor.BeforeExport -= Fail;
        Assert.Equal("old", OnDisk(path));
        Assert.True(editor.Modified);
        Assert.Equal((path, DocumentFormat.OpenXml), (options.CurrentFileName, options.CurrentFormat));
        Assert.Equal([path], Directory.GetFiles(folder)); // nothing left behind

        // The button and Ctrl+S: the old file is still there while the new one is written.
        long during = 0;
        void Look(object? sender, EventArgs e) => during = new FileInfo(path).Length;
        editor.BeforeExport += Look;
        editor.CreateCommand(RichEditCommandId.FileSave).Execute();
        editor.BeforeExport -= Look;
        Assert.True(during > 0);
        Assert.False(editor.Modified);
        Assert.Equal("old newer", OnDisk(path));

        // Save As starts the revision again, as the editor does.
        for (var i = 0; i < 3; i++) form.Save();
        var revision = editor.Document.DocumentProperties.Revision;
        using var picture = new Bitmap(20, 20);
        editor.Document.Images.Append(picture);
        form.SaveTo(Path.Combine(folder, "again.docx"), DocumentFormat.OpenXml, saveAs: true);
        Assert.True(editor.Document.DocumentProperties.Revision < revision, $"{revision}, {editor.Document.DocumentProperties.Revision}");
        Assert.Equal("again.docx - Woord", form.Text);

        // Every format in the Save As dialog takes a stream, and knows nothing of the temporary file.
        var exporters = editor.GetService<IDocumentExportManagerService>().GetExporters();
        Assert.True(exporters.Count > 10);
        foreach (var (exporter, i) in exporters.Select((e, i) => (e, i)))
        {
            var file = Path.Combine(folder, $"as{i}.{exporter.Filter.Extensions[0]}");
            var before = (options.CurrentFileName, options.CurrentFormat, editor.Document.DocumentProperties.Revision);
            Assert.True(form.SaveTo(file, exporter.Format, saveAs: true)); // nothing in it that is not saved
            Assert.True(new FileInfo(file).Length > 0, file);
            if (!file.EndsWith(".pdf")) Assert.Equal(file, options.CurrentFileName);
            else
            {
                Assert.Equal(before, (options.CurrentFileName, options.CurrentFormat, editor.Document.DocumentProperties.Revision)); // a copy
                using var stream = File.OpenRead(file);
                using var pdf = new DevExpress.Docs.Pdf.PdfDocument(stream);
                Assert.Equal(Path.GetFileNameWithoutExtension(before.CurrentFileName), pdf.Metadata.DocumentInfo.Title); // the name of the document
            }
            if (exporter.Format == DocumentFormat.Html) Assert.True(Directory.Exists(Path.ChangeExtension(file, null) + "_files"), "the pictures of " + file);
            if (exporter.Format == DocumentFormat.Html || exporter.Format == DocumentFormat.Mht) Assert.DoesNotContain("~", File.ReadAllText(file));
        }

        // A document with a password stays protected: such a file is not a zip but an OLE file.
        editor.Document.Encryption.Password = "secret";
        form.SaveTo(path, DocumentFormat.OpenXml, saveAs: false);
        Assert.Equal([0xD0, 0xCF, 0x11, 0xE0], File.ReadAllBytes(path)[..4]);
        Assert.DoesNotContain(Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories), f => Path.GetFileName(f).StartsWith('~'));
    }

    static string OnDisk(string path)
    {
        using var server = new RichEditDocumentServer();
        server.LoadDocument(path);
        return server.Text.Trim();
    }
}
