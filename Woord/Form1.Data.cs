using System.Data;
using DevExpress.XtraBars;
using DevExpress.XtraBars.Ribbon;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Repository;
using Woord.Ai;
using Woord.MailMerge;

namespace Woord
{
    /// <summary>The Data page of the ribbon: the sources, and their records as a table. The mail merge, the charts and the macros use the same records.</summary>
    public partial class Form1
    {
        readonly RepositoryItemComboBox sourceNames = new() { TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor, NullText = "Choose a source" };
        internal BarEditItem sourceChoice = null!;
        internal BarStaticItem dataInfo = null!;
        internal BarButtonItem tableButton = null!, workbookButton = null!;
        MergeSource? loaded; // where the records came from, as it was then
        bool showingSources;

        void InitializeData()
        {
            sourceChoice = new BarEditItem(ribbonControl.Manager, sourceNames) { Caption = "Source", EditWidth = 200, Hint = "Choose a source to read its records" };
            sourceChoice.ShowingEditor += (_, _) => ReloadSettings(tell: false); // another window may have changed the list
            // Afterwards, because reading turns the ribbon off while it is still busy with this choice.
            sourceChoice.EditValueChanged += (_, _) => { if (!showingSources && sourceChoice.EditValue is string name) BeginInvoke(async () => await LoadSource(name)); };
            var sources = Button("Sources", "dashboards/editdatasource;Svg", "Add or change sources: a CSV file, an Excel file, a database query or an XAF application", ShowDataSources);
            dataInfo = new BarStaticItem();
            tableButton = Button("As Table", "richedit/inserttable;Svg", "Put the records in the document as a table", InsertRecords);
            workbookButton = Button("As Workbook", "export/exporttoxlsx;Svg", "Save the records as an Excel file and open it", async () => await SaveRecords());

            var page = new RibbonPage("Data");
            foreach (var (text, items) in new (string, BarItem[])[] { ("Sources", [sources, sourceChoice, dataInfo]), ("Use", [tableButton, workbookButton]) })
            {
                var group = new RibbonPageGroup(text) { CaptionButtonVisible = DevExpress.Utils.DefaultBoolean.False };
                group.ItemLinks.AddRange(items);
                page.Groups.Add(group);
            }
            ribbonControl.Pages.Insert(ribbonControl.Pages.IndexOf(mailingsRibbonPage1) + 1, page);
            ShowSources();
        }

        /// <summary>The choice in the list is always the source of the records in this window, or empty when that has been changed since.</summary>
        void ShowSources()
        {
            showingSources = true;
            sourceNames.Items.Clear();
            sourceNames.Items.AddRange(settings.DataSources.Select(s => s.Name).ToArray());
            sourceChoice.EditValue = loaded != null && settings.DataSources.Contains(loaded) ? loaded.Name : null;
            showingSources = false;
            dataInfo.Caption = records == null ? "No data" : $"{loaded!.Name}: {records.Rows.Count} records, {records.Columns.Count} fields";
            tableButton.Enabled = workbookButton.Enabled = records != null;
        }

        void ShowDataSources()
        {
            if (!ReloadSettings()) return;
            using var form = new DataSourceForm(settings.DataSources, loaded?.Name ?? settings.ActiveDataSource);
            if (form.ShowDialog(this) != DialogResult.OK) return;
            SaveSettings(s => s.DataSources = form.Sources);
            if (form.Records is { } table) UseData(form.Source!, table);
            else ShowSources();
        }

        internal async Task LoadSource(string name)
        {
            // The list closes when the user presses another button, so this can come when that one has opened a window or is busy.
            if (busy != null || !CanFocus)
            {
                ShowSources();
                return;
            }
            // Both put the old choice back, for as long as the new records are not there.
            if (!ReloadSettings(tell: false)) ShowSources();
            if (settings.DataSources.Find(s => s.Name == name) is not { } source)
            {
                siStatus.Caption = $"{name} is no longer in the list.";
                return;
            }
            var table = new DataTable();
            try
            {
                siStatus.Caption = $"Reading {name}...";
                await RunBusy(async cancellation =>
                {
                    table = await source.LoadAsync(cancellation: cancellation);
                    cancellation.ThrowIfCancellationRequested();
                });
                if (IsDisposed) return;
                if (table.Rows.Count == 0) throw new InvalidDataException("There are no records in this data.");
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) siStatus.Caption = "Cancelled";
                return;
            }
            catch (Exception e)
            {
                if (IsDisposed) return;
                siStatus.Caption = "";
                XtraMessageBox.Show(this, $"{name} could not be read.\n\n{e.Message}", "Woord", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            UseData(source, table);
        }

        internal void UseData(MergeSource source, DataTable table)
        {
            chat?.Stop(); // it was about the old records
            var modified = richEditControl.Modified;
            (records, loaded) = (table, source);
            MergeOptions.DataSource = records;
            ShowRecord(0);
            richEditControl.Modified = modified; // only looking
            SaveSettings(s => s.ActiveDataSource = source.Name);
            ShowSources();
            siStatus.Caption = $"{records.Rows.Count} records, {records.Columns.Count} fields. Insert them with Insert Merge Field or As Table.";
        }

        void InsertRecords()
        {
            if (records == null) return;
            void Tell(string text) => XtraMessageBox.Show(this, text, "Woord", MessageBoxButtons.OK, MessageBoxIcon.Information);
            if (records.Columns.Count > DocumentTools.MaxTableColumns)
            {
                Tell($"This data has {records.Columns.Count} fields, and a table in Word has at most {DocumentTools.MaxTableColumns} columns.\nChoose fewer fields in {(loaded!.Kind == SourceKind.Xaf ? "the filter of the source, with $select" : "the query of the source")}.");
                return;
            }
            if (records.Rows.Count > DocumentTools.MaxTableRows && XtraMessageBox.Show(this, $"This data has {records.Rows.Count} records. A table gets at most {DocumentTools.MaxTableRows}.\n\nInsert the first {DocumentTools.MaxTableRows}?",
                "Woord", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Cursor.Current = Cursors.WaitCursor;
            bool inserted;
            try { inserted = new DocumentTools(richEditControl, () => records).InsertTable(records, DocumentTools.MaxTableRows); }
            finally { Cursor.Current = Cursors.Default; }
            if (!inserted) Tell("A table cannot go here. The document may be protected, or cells of a table are selected.");
            richEditControl.Focus();
        }

        async Task SaveRecords()
        {
            if (records is not { } table) return;
            var name = string.Join("_", loaded!.Name.Split(Path.GetInvalidFileNameChars()));
            using var dialog = new XtraSaveFileDialog { Filter = "Excel workbook|*.xlsx", DefaultExt = "xlsx", FileName = name + ".xlsx" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            // "Sales.2026" would get no extension, and then opens as a document. The dialog has not asked about the longer name.
            var added = !Path.GetExtension(dialog.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase);
            var path = dialog.FileName + (added ? ".xlsx" : "");
            try
            {
                siStatus.Caption = $"Saving {Path.GetFileName(path)}...";
                await RunBusy(cancellation => Write(() => SafeFile.Write(path, stream => ExcelFile.Write(table, stream, cancellation), overwrite: !added), cancellation));
                if (IsDisposed) return;
                siStatus.Caption = $"{table.Rows.Count} records saved in {path}";
                Program.OpenWindow(path);
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) siStatus.Caption = "Cancelled";
            }
            catch (Exception e)
            {
                if (IsDisposed) return;
                siStatus.Caption = "";
                XtraMessageBox.Show(this, $"The records could not be saved.\n\n{e.Message}", "Woord", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
