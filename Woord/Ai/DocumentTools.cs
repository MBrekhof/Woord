using System.ComponentModel;
using System.Data;
using System.Runtime.CompilerServices;
using System.Text;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using DevExpress.XtraRichEdit.Export;
using Microsoft.Extensions.AI;
using Woord.Macros;

namespace Woord.Ai;

/// <summary>What the chat can do with the open document. Every change is one undo step.</summary>
/// <param name="image">Shows the description of a picture and has it made; null when the user does not want it. Without it there is no tool for pictures.</param>
/// <param name="track">Whether every change has to be a tracked one, also when the user is not tracking changes.</param>
/// <param name="databases">Without it there are no tools for questions to a database.</param>
public sealed partial class DocumentTools(RichEditControl editor, Func<DataTable?> records, Func<string, ImageShape, CancellationToken, MadeImage?>? image = null, Func<bool>? track = null, Databases? databases = null)
{
    internal const string Author = "Woord AI";
    const int MaxCharacters = 20000;

    // Bullets and numbers are not in the text itself, so replace_text would never find them.
    static readonly PlainTextDocumentExporterOptions TextOnly = new() { ExportBulletsAndNumbering = false };

    public IEnumerable<AIFunction> Functions() =>
    [
        Create(ReadDocument, "read_document", "Reads the document as numbered paragraphs, headings marked with # and list items with -. A chart shows as [chart 1: type, title]. Those marks and the numbers are not part of the text. Long documents come in parts.", reads: true),
        Create(ReadSelection, "read_selection", "Reads the text the user has selected.", reads: true),
        Create(ReplaceText, "replace_text", "Replaces a piece of text in the document. The text to find must match exactly, capitals included. Keeps the formatting of the text it replaces, unless the new text is Markdown."),
        Create(ReplaceSelection, "replace_selection", "Replaces the text the user has selected."),
        Create(InsertText, "insert_text", "Inserts new text in the document, as new paragraphs after an existing one or at the cursor."),
        Create(ListMergeFields, "list_merge_fields", "Lists the columns of the CSV or database data that the user has chosen, for insert_data_chart and as mail merge fields. In inserted text, {{Name}} becomes a merge field.", reads: true),
        Create(InsertChart, "insert_chart", "Puts a chart in the document from numbers that you give: those of a table or text in the document, or of the user. Read them first and never make them up. Afterwards list the numbers you used in your answer."),
        Create(InsertDataChart, "insert_data_chart", "Puts a chart in the document from the CSV or database data that the user has chosen. Woord calculates the numbers from the rows; you only choose the columns and do not get to see the values."),
        Create(ChangeChart, "change_chart", "Changes a chart in the document: its type, its title, taking out groups or series by name, or all its numbers."),
        .. image == null ? (AIFunction[])[] : [Create(InsertImage, "insert_image", "Has an image model make a picture and puts it in the document. Only when the user asks for a picture; for numbers use a chart. The user first gets to see the description, can change it, and decides about the picture.")],
        .. databases == null ? (AIFunction[])[] :
        [
            Create(ListTables, "list_tables", "Lists the tables and columns of a database that the user has set up on the Data page. Only their names and types, never records. Without a source it gives the names of the databases when there are more.", reads: true),
            Create(AskData, "ask_data", "For a question about what is in such a database. Shows your query to the user, who can change it, runs it, and decides whether the answer goes in the document as a table or a chart. You do not get to see the records. Call list_tables first.")
        ]
    ];

    AIFunction Create(Delegate method, string name, string description, bool reads = false) => new OnUiThread(AIFunctionFactory.Create(method, name, description), editor, reads);

    string ReadDocument([Description("Number of the first paragraph to read")] int first = 1)
    {
        var paragraphs = editor.Document.Paragraphs;
        var deleted = Deleted(editor.Document);
        var charts = Charts();
        var text = new StringBuilder();
        var number = Math.Max(1, first);
        for (; number <= paragraphs.Count && text.Length < MaxCharacters; number++)
        {
            var paragraph = paragraphs[number - 1];
            var line = $"{Text(editor.Document, paragraph.Range, deleted).Trim()} {Marks(charts, paragraph.Range)}".Trim();
            var mark = paragraph.OutlineLevel > 0 ? new string('#', paragraph.OutlineLevel) + " " : paragraph.IsInList ? "- " : "";
            if (line.Length > 0) text.AppendLine($"{number}: {mark}{line}");
        }
        if (text.Length == 0) return first > 1 ? $"The document has only {paragraphs.Count} paragraphs." : "The document is empty.";
        return number > paragraphs.Count ? text.ToString() : $"{text}(There is more: {paragraphs.Count} paragraphs in all. Continue with first={number}.)";
    }

    string ReadSelection() => SelectedText() is { Length: > 0 } text ? text : "Nothing is selected.";

    public string SelectedText()
    {
        var selection = editor.Document.Selection;
        if (selection.Length == 0) return "";
        var part = selection.BeginUpdateDocument();
        try
        {
            var deleted = Deleted(part);
            var charts = part.GetSubDocumentType() == SubDocumentType.Main ? Charts() : [];
            return string.Join("\n", editor.Document.Selections.Select(s => $"{Text(part, s, deleted).Trim()} {Marks(charts, s)}".Trim()));
        }
        finally { selection.EndUpdateDocument(part); }
    }

    /// <summary>What tracked changes have removed is still in the document, but no longer part of its text.</summary>
    List<DocumentRange> Deleted(SubDocument part) =>
        [.. editor.Document.Revisions.Get(part).Where(r => r.Type is RevisionType.Deleted or RevisionType.MovedFrom or RevisionType.TableRowDeleted or RevisionType.TableCellDeleted).Select(r => r.Range).OrderBy(r => r.Start.ToInt())];

    /// <summary>Whether anything between two places has not been removed by a tracked change.</summary>
    bool HasText(SubDocument part, int from, int to)
    {
        foreach (var gone in Deleted(part))
        {
            if (from >= to || gone.Start.ToInt() > from) break;
            from = Math.Max(from, gone.End.ToInt());
        }
        return from < to;
    }

    /// <summary>Whether new text can go in this paragraph. Not in a heading or list item of which the text was removed: that comes back when the user rejects.</summary>
    bool IsFree(SubDocument part, Paragraph paragraph) => IsEmpty(part, paragraph) && (paragraph.Range.Length == 1 || (paragraph.OutlineLevel == 0 && !paragraph.IsInList));

    bool IsEmpty(SubDocument part, Paragraph paragraph) => !HasText(part, paragraph.Range.Start.ToInt(), paragraph.Range.End.ToInt() - 1);

    static string Text(SubDocument part, DocumentRange range, List<DocumentRange> deleted)
    {
        var text = new StringBuilder();
        var (at, end) = (range.Start.ToInt(), range.End.ToInt());
        foreach (var gone in deleted.Where(d => d.Start.ToInt() < end && d.End.ToInt() > at))
        {
            if (gone.Start.ToInt() > at) text.Append(part.GetText(part.CreateRange(at, gone.Start.ToInt() - at), TextOnly));
            at = Math.Max(at, gone.End.ToInt());
        }
        return at < end ? text.Append(part.GetText(part.CreateRange(at, end - at), TextOnly)).ToString() : text.ToString();
    }

    IReadOnlyList<string> MergeFields() => records() is { } table ? [.. table.Columns.Cast<DataColumn>().Select(c => c.ColumnName)] : [];

    DocumentRange[] Find(string text)
    {
        // The editor looks through what it shows, and with All Markup or Original that includes what tracked changes have removed.
        var review = editor.Options.Annotations.TrackChanges;
        var shown = review.DisplayForReviewMode;
        editor.Document.BeginUpdate(); // nothing is drawn in between, or the user would lose their place
        if (editor.Document.Revisions.Any()) review.DisplayForReviewMode = DisplayForReviewMode.SimpleMarkup;
        try
        {
            var found = editor.Document.FindAll(text, SearchOptions.CaseSensitive);
            // A line end within a paragraph (Shift+Enter) reads the same, but is another character.
            return found.Length > 0 || !text.Contains('\n') ? found : editor.Document.FindAll(text.ReplaceLineEndings("\v"), SearchOptions.CaseSensitive);
        }
        finally
        {
            review.DisplayForReviewMode = shown;
            editor.Document.EndUpdate();
        }
    }

    /// <summary>The last paragraph, or the one that ends the only occurrence of a text.</summary>
    Paragraph? FindParagraph(string after, bool atEnd, out string problem)
    {
        var document = editor.Document;
        problem = "";
        if (atEnd) return document.Paragraphs[^1];
        var found = Find(after);
        if (found.Length == 1) return document.Paragraphs.Get(found[0].End.ToInt() > found[0].Start.ToInt() ? document.CreatePosition(found[0].End.ToInt() - 1) : found[0].Start);
        problem = found.Length == 0 ? "the text to insert after is not in the document." : $"the text to insert after occurs {found.Length} times. Take more of it.";
        return null;
    }

    /// <summary>The paragraph that something in a paragraph of its own comes after, or null and what is the matter.</summary>
    Paragraph? Place(string after, bool atEnd, string what, out string problem)
    {
        if (atEnd || !string.IsNullOrEmpty(after)) return FindParagraph(after, atEnd, out problem);
        problem = $"The cursor is in a header, footer or text box, where {what} cannot go. Use after or at_end.";
        var caret = editor.Document.CaretPosition;
        var part = caret.BeginUpdateDocument();
        var inText = part.GetSubDocumentType() == SubDocumentType.Main;
        caret.EndUpdateDocument(part);
        return inText ? editor.Document.Paragraphs.Get(caret) : null;
    }

    /// <summary>An empty paragraph after this one, or this one when it is empty. Only within <see cref="Change"/>.</summary>
    Paragraph OwnParagraph(Paragraph paragraph, SubDocument? part = null)
    {
        var document = part ?? editor.Document;
        if (paragraph.Range.Length == 1 && (paragraph.IsInList || paragraph.OutlineLevel > 0) && editor.Document.TrackChanges.Enabled)
        {
            // In front of the empty heading or list item, which stays: its format would not come back when the user rejects.
            var start = paragraph.Range.Start.ToInt();
            document.InsertText(document.CreatePosition(start), "\r\n");
            paragraph = document.Paragraphs.Get(document.CreatePosition(start));
        }
        else if (!IsFree(document, paragraph) || paragraph.Range.Length > 1 && paragraph.LineSpacingType != ParagraphLineSpacing.Single)
        {
            var end = paragraph.Range.End.ToInt() - 1;
            document.InsertText(document.CreatePosition(end), "\r\n");
            paragraph = document.Paragraphs.Get(document.CreatePosition(end + 1));
        }
        if (paragraph.IsInList) document.Paragraphs.RemoveNumberingFromParagraph(paragraph);
        if (paragraph.OutlineLevel > 0)
        {
            paragraph.Style = editor.Document.ParagraphStyles[0]; // the one that all others come from
            paragraph.OutlineLevel = 0;
        }
        paragraph.LineSpacingType = ParagraphLineSpacing.Single; // a fixed height would cut a chart or picture off
        return paragraph;
    }

    /// <summary>The room for text on a page, in the narrowest column when there are more.</summary>
    SizeF TextSize(Paragraph paragraph)
    {
        // ponytail: a table cell may be narrower still; Word makes the cell wider then.
        var section = editor.Document.GetSection(paragraph.Range.Start);
        var (page, margins, columns) = (section.Page, section.Margins, section.Columns.GetColumns());
        // DevExpress gives the size of the paper upright, also when the page lies on its side.
        var (width, height) = page.Landscape ? (page.Height, page.Width) : (page.Width, page.Height);
        width -= margins.Left + margins.Right;
        // And it gives columns of equal width as if the page had no margins.
        if (columns.Count > 1) width = Math.Min(columns.Min(c => c.Width), (width - columns.Take(columns.Count - 1).Sum(c => c.Spacing)) / columns.Count);
        return new(width, height - margins.Top - margins.Bottom);
    }

    string ReplaceText(
        [Description("The exact text to find. Take enough of it to be unique.")] string find,
        [Description("The new text, Markdown allowed. Empty deletes the text.")] string replacement,
        [Description("Replace every occurrence instead of exactly one")] bool all = false)
    {
        if (string.IsNullOrEmpty(find)) return "Error: the text to find is empty.";
        var document = editor.Document;
        var found = Find(find).Select(r => (Start: r.Start.ToInt(), r.Length)).ToArray(); // not the ranges: one grows when text goes in right behind it
        if (found.Length == 0) return "Error: that text is not in the document. Read it again and copy the text exactly.";
        if (found.Length > 1 && !all) return $"Error: that text occurs {found.Length} times. Take more of the text around it, or set all.";
        // Line ends that the old and the new text share stay where they are.
        var (old, text) = (find.ReplaceLineEndings("\n"), replacement.ReplaceLineEndings("\n"));
        var front = 0;
        while (front < old.Length && front < text.Length && old[front] == '\n' && text[front] == '\n') front++;
        var back = 0;
        while (back < old.Length - front && back < text.Length - front && old[^(back + 1)] == '\n' && text[^(back + 1)] == '\n') back++;
        var stayed = false;
        Change(document, () =>
        {
            foreach (var range in found.Reverse())
            {
                var part = document.CreateRange(range.Start + front, range.Length - front - back);
                var rest = text[front..^back];
                if (old.Trim('\n').Length == 0) // paragraphs are joined or blank lines added: that is meant literally
                {
                    if (part.Length > 0) document.Delete(part);
                    part = document.CreateRange(part.Start, 0);
                    if (rest.Trim('\n').Length == 0)
                    {
                        document.InsertText(part.Start, rest.ReplaceLineEndings("\r\n"));
                        continue;
                    }
                }
                stayed |= Replace(document, part, rest);
            }
        });
        var kept = stayed && old.Length > 1 && old.IndexOf('\n') == old.Length - 1 && !text.EndsWith('\n') ? " The end of the paragraph stayed; to join two paragraphs, find text of both." : "";
        return (found.Length == 1 ? "Replaced." : $"Replaced {found.Length} times.") + kept;
    }

    string ReplaceSelection([Description("The new text, Markdown allowed")] string text)
    {
        var selection = editor.Document.Selection;
        if (selection.Length == 0) return "Error: nothing is selected. Use insert_text or replace_text.";
        if (editor.Document.Selections.Count > 1) return "Error: several separate pieces are selected. Use replace_text for each of them.";
        var part = selection.BeginUpdateDocument();
        try { Change(part, () => Replace(part, selection, text)); }
        finally { selection.EndUpdateDocument(part); }
        return "Replaced.";
    }

    string InsertText(
        [Description("The text to insert, Markdown allowed")] string text,
        [Description("Exact text from the paragraph to insert after. Leave out to insert at the cursor.")] string after = "", // not nullable: Google takes one type for a parameter
        [Description("Insert at the end of the document")] bool at_end = false)
    {
        var document = editor.Document;
        if (at_end || !string.IsNullOrEmpty(after))
        {
            if (FindParagraph(after, at_end, out var problem) is not { } paragraph) return $"Error: {problem}";
            Change(document, () =>
            {
                var place = paragraph.Range.Start; // an empty paragraph is where the text can go
                if (!IsFree(document, paragraph))
                {
                    var end = paragraph.Range.End.ToInt() - 1;
                    document.InsertText(document.CreatePosition(end), "\r\n");
                    place = document.CreatePosition(end + 1);
                }
                Markdown.Insert(document, place, text, MergeFields(), normal: paragraph.OutlineLevel > 0); // no second heading
            });
        }
        else
        {
            var caret = document.CaretPosition;
            var part = caret.BeginUpdateDocument();
            try
            {
                Change(part, () => Replace(part, part.CreateRange(caret, 0), text));
            }
            finally { caret.EndUpdateDocument(part); }
        }
        return "Inserted.";
    }

    string ListMergeFields() => MergeFields() is { Count: > 0 } names ? string.Join("\n", names) : "No data has been chosen. The user can do that on the Data page.";

    /// <summary>The new text goes in first, inside the old, so that it takes over the formatting. True when the end of the paragraph was asked for but stayed.</summary>
    bool Replace(SubDocument document, DocumentRange range, string text)
    {
        // Leave the last paragraph mark alone, or the next paragraph would be glued on.
        var length = range.Length;
        if (length > 0 && document.Paragraphs.Get(document.CreatePosition(range.End.ToInt() - 1)).Range.End.ToInt() == range.End.ToInt()) length--;
        var stays = length < range.Length; // now, because the range moves along with the changes
        var (first, start) = (range.Start, range.Start.ToInt());
        if (text.Trim('\r', '\n').Length == 0)
        {
            document.Delete(range);
            Break(document, first.ToInt(), first.ToInt(), text); // further to the front when the text was all of a link, because the link goes too
            return false;
        }
        if (Markdown.HasBlocks(text))
        {
            var last = document.CreatePosition(start + length); // both move along: with all of a link its field goes too
            if (length > 0) document.Delete(document.CreateRange(start, length));
            start = Outside(document, first.ToInt());
            var mark = document.Paragraphs.Get(last).Range.End.ToInt() - 1;
            var fromEnd = document.Range.End.ToInt() - mark;
            var front = document.Paragraphs.Get(document.CreatePosition(start)).Range.Start.ToInt();
            var atFront = !HasText(document, front, start);
            if (atFront) start = front; // in front of what was removed, or a line would be left there
            // With tracked changes what was removed is still there, and nothing else up to the end of its paragraph.
            var crossedOut = editor.Document.TrackChanges.Enabled && mark > start && !HasText(document, start, mark);
            // The blocks go in a paragraph of their own, so that Reject finds the old one as it was.
            if (crossedOut && atFront) document.InsertText(document.CreatePosition(start), "\r\n");
            var end = Markdown.Insert(document, document.CreatePosition(start), text, MergeFields()).End.ToInt();
            Break(document, start, end, text);
            if (crossedOut) DeleteMark(document, document.Range.End.ToInt() - fromEnd);
            return stays;
        }
        // One character in from the start, so that the formatting is that of the old text and not of what comes before it.
        // Tracked, the old text would then be in two pieces to accept, so there it goes behind it.
        var ahead = editor.Document.TrackChanges.Enabled ? length : Math.Min(1, length);
        var before = document.Range.Length;
        var added = Markdown.Insert(document, document.CreatePosition(start + ahead), text, MergeFields());
        var inserted = document.Range.Length - before;
        if (length > ahead) document.Delete(document.CreateRange(start + ahead + inserted, length - ahead));
        if (ahead > 0) document.Delete(document.CreateRange(start, ahead));
        Break(document, start, added.End.ToInt(), text);
        return stays;
    }

    /// <summary>The place itself, or the nearest one outside a link, field or table row that a tracked change removed: what goes in there is lost on Accept.</summary>
    int Outside(SubDocument document, int at)
    {
        foreach (var field in document.Fields)
            if (field.Range.Start.ToInt() < at && field.Range.End.ToInt() > at && !HasText(document, field.Range.Start.ToInt(), field.Range.End.ToInt())) at = field.Range.Start.ToInt();
        foreach (var row in editor.Document.Revisions.Get(document).Where(r => r.Type == RevisionType.TableRowDeleted).Select(r => r.Range).OrderBy(r => r.Start.ToInt()))
            if (row.Start.ToInt() <= at && row.End.ToInt() > at) at = row.End.ToInt();
        return at;
    }

    /// <summary>
    /// A paragraph of which a tracked change removed all of the text still has its mark, and would be an empty line once the user accepts.
    /// The mark goes too, but not where DevExpress would join what does not belong together: then the empty line stays.
    /// </summary>
    void DeleteMark(SubDocument document, int mark)
    {
        if (mark + 1 >= document.Range.End.ToInt()) return;
        TableCell? Cell(int at) => document.Tables.GetTableCell(document.CreatePosition(at));
        if (!Equals(Cell(mark)?.Range.Start.ToInt(), Cell(mark + 1)?.Range.Start.ToInt())) return;
        // A mark that is a tracked insertion of ours would be gone at once.
        if (editor.Document.Revisions.Get(document).Any(r => r.Type == RevisionType.Inserted && r.Range.Start.ToInt() <= mark && r.Range.End.ToInt() > mark)) return;
        document.Delete(document.CreateRange(mark, 1));
    }

    /// <summary>A line end at the edge of the new text starts a new paragraph there, unless one starts or ends there already.</summary>
    void Break(SubDocument document, int start, int end, string text)
    {
        void At(int position)
        {
            position = Math.Min(position, document.Range.End.ToInt() - 1);
            var paragraph = document.Paragraphs.Get(document.CreatePosition(position)).Range;
            if (HasText(document, paragraph.Start.ToInt(), position) && HasText(document, position, paragraph.End.ToInt() - 1)) document.InsertText(document.CreatePosition(position), "\r\n");
        }
        if (end > start && text.EndsWith('\n')) At(end);
        if (text.StartsWith('\n') || text.StartsWith('\r')) At(start);
    }

    bool Tracks => track?.Invoke() == true;

    void Change(SubDocument document, Action change)
    {
        if (editor.ReadOnly || !editor.Enabled) throw new InvalidOperationException("The document cannot be changed right now.");
        var (tracking, annotations) = (TrackingOf(EditorLocks.ModelOf(((IRichEditControl)editor).InnerControl)), editor.Options.Annotations);
        var before = (tracking.Enabled, tracking.TrackFormatting, annotations.Author);
        document.BeginUpdate();
        try
        {
            // Only text and tables that come and go. DevExpress also finds formatting that nobody changed: a list item that gets
            // a paragraph after it would lose its bullet when the user rejects that paragraph.
            tracking.TrackFormatting = false;
            if (Tracks) (tracking.Enabled, annotations.Author) = (true, Author);
            var old = tracking.Enabled ? Old(document) : [];
            change();
            if (tracking.Enabled) PutBack(old, Old(document));
        }
        finally
        {
            (tracking.Enabled, tracking.TrackFormatting, annotations.Author) = before; // first, because tracking is saved in the document
            document.EndUpdate();
        }
    }

    record struct Format(Paragraph Paragraph, bool Blank, ParagraphStyle Style, int List, int Level);

    /// <summary>For each paragraph that is there when what this author inserted is rejected: the one that it then gets its format from.</summary>
    List<Format> Old(SubDocument document)
    {
        var author = editor.Options.Annotations.Author ?? "";
        var added = editor.Document.Revisions.Get(document)
            .Where(r => r.Type is RevisionType.Inserted or RevisionType.MovedTo or RevisionType.TableRowInserted or RevisionType.TableCellInserted && (r.Author ?? "") == author)
            .Select(r => (Start: r.Range.Start.ToInt(), End: r.Range.End.ToInt())).Order().ToArray();
        var old = new List<Format>();
        Paragraph? first = null;
        var next = 0;
        foreach (var paragraph in document.Paragraphs)
        {
            var (at, end) = (paragraph.Range.Start.ToInt(), paragraph.Range.End.ToInt());
            while (next < added.Length && added[next].End <= at) next++;
            var markAdded = false;
            for (var i = next; i < added.Length && added[i].Start < end; i++)
            {
                if (added[i].Start <= at) at = Math.Max(at, added[i].End);
                markAdded |= added[i].End >= end;
            }
            if (at < end) first ??= paragraph;
            if (markAdded || first == null) continue;
            old.Add(new(first, first == paragraph && at == end - 1, first.Style, first.ListIndex, first.ListLevel));
            first = null;
        }
        return old;
    }

    /// <summary>DevExpress gives a paragraph the style of what is removed in front of it or inserted in it, and Reject would leave it at that.</summary>
    static void PutBack(List<Format> before, List<Format> after)
    {
        if (before.Count != after.Count) return;
        foreach (var (was, now) in before.Zip(after))
        {
            if (was.Blank && now.Paragraph.Range.Length > 1) continue; // new text went in there, with a format of its own
            if (was.Style.Name != now.Style.Name) now.Paragraph.Style = was.Style;
            if (was.List != now.List) now.Paragraph.ListIndex = was.List;
            if (was.List >= 0 && was.Level != now.Paragraph.ListLevel) now.Paragraph.ListLevel = was.Level;
        }
    }

    // Internal to DevExpress, so check it at the next upgrade: tests in DataTests and TrackedEditsTests fail when it is gone. The public
    // Document.TrackChanges.TrackFormatting cannot be set in 26.2.3: it assigns its own old value.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_DocumentTrackChangesOptions")]
    static extern DevExpress.XtraRichEdit.Model.DocumentTrackChangesOptions TrackingOf(DevExpress.XtraRichEdit.Model.DocumentModel model);

    /// <summary>Tool calls arrive on a worker thread; the editor belongs to the thread of its window.</summary>
    sealed class OnUiThread(AIFunction inner, RichEditControl control, bool reads) : DelegatingAIFunction(inner)
    {
        protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) =>
            await control.InvokeAsync(async _ =>
            {
                cancellationToken.ThrowIfCancellationRequested(); // Stop may have come while this call was waiting its turn
                // DevExpress stops only the keyboard: its document API changes a protected document as well.
                // None: only the formatting is locked, and then the user can type as well.
                if (!reads && control.Document is { IsDocumentProtected: true, ProtectionType: not DocumentProtectionType.None }) return "Error: the document is protected, so it cannot be changed. The user can stop that on the Review page.";
                return await base.InvokeCoreAsync(arguments, cancellationToken);
            }, cancellationToken);
    }
}
