using System.Data;
using System.Diagnostics;
using DevExpress.XtraBars;
using DevExpress.XtraBars.Ribbon;
using DevExpress.XtraEditors;
using DevExpress.XtraRichEdit;
using Woord.MailMerge;

namespace Woord
{
    /// <summary>Adds to the built-in Mail Merge page what it lacks: choosing the records, browsing them and producing output.</summary>
    public partial class Form1
    {
        DataTable? records;
        BarStaticItem recordPosition = null!;
        BarItem[] needRecords = [];

        void InitializeMailMerge()
        {
            var select = Button("Select Data", "dashboards/editdatasource;Svg", "Choose a CSV file or a database query", SelectMergeData);
            var first = Button("First", "arrows/doublefirst;Svg", "First record", () => ShowRecord(0));
            var previous = Button("Previous", "arrows/prev;Svg", "Previous record", () => ShowRecord(MergeOptions.ActiveRecord - 1));
            var next = Button("Next", "arrows/next;Svg", "Next record", () => ShowRecord(MergeOptions.ActiveRecord + 1));
            var last = Button("Last", "arrows/doublelast;Svg", "Last record", () => ShowRecord(records!.Rows.Count - 1));
            recordPosition = new BarStaticItem { Caption = "No data" };
            var one = Button("To One File", "save/save;Svg", "All letters in one Word document or PDF", MergeToOneFile);
            var many = Button("File per Record", "save/saveall;Svg", "Every letter in a file of its own", MergeToFiles);
            needRecords = [first, previous, next, last, one, many];

            RibbonPageGroup Group(string text, params BarItem[] items)
            {
                var group = new RibbonPageGroup(text) { CaptionButtonVisible = DevExpress.Utils.DefaultBoolean.False };
                group.ItemLinks.AddRange(items);
                return group;
            }
            mailingsRibbonPage1.Groups.Insert(0, Group("Data", select));
            mailingsRibbonPage1.Groups.Add(Group("Browse", first, previous, recordPosition, next, last));
            mailingsRibbonPage1.Groups.Add(Group("Finish", one, many));
            richEditControl.Options.Fields.UseCurrentCultureDateTimeFormat = true; // otherwise dates come out the American way
            ShowMergeState();
        }

        BarButtonItem Button(string caption, string image, string hint, Action action)
        {
            var item = new BarButtonItem(ribbonControl.Manager, caption) { Hint = hint, RibbonStyle = RibbonItemStyles.Large };
            item.ImageOptions.ImageUri.Uri = image;
            item.ItemClick += (_, _) => action();
            return item;
        }

        RichEditMailMergeOptions MergeOptions => richEditControl.Options.MailMerge;

        void SelectMergeData()
        {
            using var form = new DataSourceForm(settings.MergeSource);
            if (form.ShowDialog(this) != DialogResult.OK) return;
            SaveSettings(s => s.MergeSource = form.Source);
            records = form.Records;
            MergeOptions.DataSource = records;
            ShowRecord(0);
            siStatus.Caption = $"{records.Rows.Count} records, {records.Columns.Count} fields. Insert them with Insert Merge Field.";
        }

        void ShowRecord(int index)
        {
            if (records == null) return;
            var modified = richEditControl.Modified;
            MergeOptions.ActiveRecord = Math.Clamp(index, 0, records.Rows.Count - 1);
            MergeOptions.ViewMergedData = true;
            richEditControl.Modified = modified; // only looking
            ShowMergeState();
        }

        /// <summary>A template that has just been opened still shows the values it was saved with.</summary>
        void RefreshRecord()
        {
            if (records == null) return;
            MergeOptions.ViewMergedData = false;
            ShowRecord(MergeOptions.ActiveRecord);        }

        void ShowMergeState()
        {
            foreach (var item in needRecords) item.Enabled = records != null;
            recordPosition.Caption = records == null ? "No data" : $"{MergeOptions.ActiveRecord + 1} of {records.Rows.Count}";
        }

        /// <summary>The document as docx; merge fields are saved as fields, also while the merged data is showing.</summary>
        byte[]? MergeTemplate()
        {
            if (richEditControl.Document.Fields.Any(f => richEditControl.Document.GetText(f.CodeRange).TrimStart().StartsWith("MERGEFIELD", StringComparison.OrdinalIgnoreCase)))
                return richEditControl.SaveDocument(DocumentFormat.OpenXml);
            // There may be some in a header or a text box, so this is not a reason to refuse.
            return XtraMessageBox.Show(this, "The text has no merge fields, so every copy will be the same.\nAdd them with Insert Merge Field.\n\nContinue anyway?",
                "Woord", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes ? richEditControl.SaveDocument(DocumentFormat.OpenXml) : null;
        }

        async void MergeToOneFile()
        {
            if (MergeTemplate() is not { } template) return;
            using var dialog = new XtraSaveFileDialog { Filter = "Word document|*.docx|PDF|*.pdf", DefaultExt = "docx", FileName = "Merged" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            var path = dialog.FileName;
            await RunMerge(async (progress, cancellation) =>
            {
                await Task.Run(() => MergeOutput.OneFile(template, records!, path, Count(progress), cancellation), cancellation);
                // The template stays open here; a Word document gets a window of its own.
                if (Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                else Program.OpenWindow(path);
                return $"Merged {records!.Rows.Count} records into {path}";
            });
        }

        async void MergeToFiles()
        {
            if (MergeTemplate() is not { } template) return;
            using var form = new FilePerRecordForm(records!, settings.MergeFilePattern);
            if (form.ShowDialog(this) != DialogResult.OK) return;
            SaveSettings(s => s.MergeFilePattern = form.Pattern);
            var (folder, pattern, extension) = (form.Folder, form.Pattern, form.Extension);
            await RunMerge(async (progress, cancellation) =>
            {
                var count = await Task.Run(() => MergeOutput.FilePerRecord(template, records!, folder, pattern, extension, Count(progress), cancellation), cancellation);
                Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
                return $"Saved {count} files in {folder}";
            });
        }

        Progress<int> Count(Action<string> show) => new(n => show(n < records!.Rows.Count ? $"Merging {n} of {records.Rows.Count}" : "Saving"));

        async Task RunMerge(Func<Action<string>, CancellationToken, Task<string>> merge)
        {
            var result = "";
            try
            {
                await RunBusy(async cancellation => result = await merge(text => { if (busy != null) siStatus.Caption = text; }, cancellation));
                if (!IsDisposed) siStatus.Caption = result;
            }
            catch (OperationCanceledException) { if (!IsDisposed) siStatus.Caption = "Cancelled. Files that were already written are still there."; }
            catch (Exception e)
            {
                if (IsDisposed) return;
                siStatus.Caption = "";
                XtraMessageBox.Show(this, $"The merge stopped.\n\n{e.Message}", "Woord", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
