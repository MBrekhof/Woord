using System.ComponentModel;
using System.Data;
using DevExpress.XtraRichEdit.API.Native;
using Woord.MailMerge;

namespace Woord.Ai;

/// <summary>What the chat may do with the databases on the Data page.</summary>
/// <param name="Sources">Those that are a database, as they are now.</param>
/// <param name="AllowNames">Asks the user whether the names of the tables and columns may go to the provider of the model.</param>
/// <param name="Ask">Shows the query. Null when the user closes the window.</param>
public sealed record Databases(Func<IReadOnlyList<MergeSource>> Sources, Func<MergeSource, bool> AllowNames, Func<MergeSource, string, ChartKind?, CancellationToken, Answer?> Ask);

/// <summary>The records of a query, for a table or a chart; or what is wrong with the query, when the user wants the chat to correct it.</summary>
public sealed record Answer(DataTable Records, ChartKind? Kind, ChartNumbers? Numbers, string? Problem = null);

/// <summary>Questions to a database. The chat writes the query, the user reads it and runs it. No record and no error that can hold one goes to the chat.</summary>
public sealed partial class DocumentTools
{
    const int MaxQuery = 10000;

    async Task<string> ListTables(
        [Description("Name of the source, as this tool gives it. May be empty when there is only one.")] string source = "",
        [Description("Only these tables, one per line. Empty for all.")] string tables = "",
        CancellationToken cancellation = default)
    {
        try
        {
            if (Source(source, out var problem) is not { } database) return problem;
            var allowed = databases!.AllowNames(database);
            cancellation.ThrowIfCancellationRequested();
            if (!allowed) return "The user does not want you to see the names of the tables. Do not ask again.";
            var all = await database.ColumnsAsync(cancellation);
            var wanted = Lines(tables);
            static string Bare(string name) => name.Replace("[", "").Replace("]", "").Replace("\"", "");
            if (wanted.Length > 0) all = [.. all.Where(t => wanted.Any(w => ("." + Bare(t.Table)).EndsWith("." + Bare(w), StringComparison.OrdinalIgnoreCase)))];
            var head = $"{database.Name}, a {database.KindName} database:\n";
            var text = string.Join("\n", all.Select(t => $"{t.Table}: {t.Columns}"));
            if (text.Length <= MaxCharacters) return head + (all.Count == 0 ? "No tables found." : text);
            text = string.Join("\n", all.Select(t => t.Table));
            if (text.Length > MaxCharacters) text = text[..text.LastIndexOf('\n', MaxCharacters)] + "\n(and more)";
            return $"{head}{text}\n\nThere are too many to show the columns. Call this again with the tables you need.";
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancellation.IsCancellationRequested) { return $"Error: the database could not be read ({e.GetType().Name}). The user can check the connection on the Data page, under Sources."; }
    }

    string AskData(
        [Description("Name of the source, as list_tables gives it")] string source,
        [Description("One SELECT, in the SQL of that kind of database. Let it group, add up and sort, and give the columns names that the reader of the document understands. For a chart: the groups in the first column, every group once, and numbers in the others.")] string query,
        [Description("table, or for a chart: column, bar, line, area, pie, doughnut or scatter")] string show_as = "table",
        [Description("Title above a chart, in the language of the document")] string title = "",
        [Description("Exact text from the paragraph to put it after. Leave out for the place of the cursor.")] string after = "",
        [Description("Put it at the end of the document")] bool at_end = false,
        CancellationToken cancellation = default)
    {
        const string What = "a table or chart";
        try
        {
            if (string.IsNullOrWhiteSpace(source)) return "Error: which source? list_tables gives the names.";
            if (Source(source, out var problem) is not { } database) return problem;
            if (string.IsNullOrWhiteSpace(query)) return "Error: the query is empty.";
            if (query.Length > MaxQuery) return $"Error: the query has {query.Length} characters. Use at most {MaxQuery}.";
            ChartKind? kind = show_as.Trim().Equals("table", StringComparison.OrdinalIgnoreCase) ? null : Kind(show_as);
            if (editor.ReadOnly || !editor.Enabled) return "Error: the document cannot be changed right now.";
            if (Place(after, at_end, What, out problem) == null) return $"Error: {problem}";

            var answer = databases!.Ask(database, query, kind, cancellation);
            cancellation.ThrowIfCancellationRequested(); // then it was not the user who closed the window
            if (answer == null) return "The user closed the window without an answer. Do not try again unless the user asks for it.";
            if (answer.Problem != null) return $"The query did not run, and the user asks you to correct it. The database says: {answer.Problem}";

            // The window can have been open for minutes.
            if (editor.IsDisposed || editor.ReadOnly || !editor.Enabled) return "Error: the document cannot be changed right now.";
            if (Place(after, at_end, What, out problem) is not { } paragraph) return $"Error: {problem}";
            if (answer.Numbers is { } numbers) return $"Inserted as chart {Insert(answer.Kind!.Value, title, numbers, after, at_end)}, a {answer.Kind} chart. You do not get to see the numbers.";
            InsertTable(answer.Records, paragraph);
            return $"Inserted as a table with {Math.Min(answer.Records.Rows.Count, MaxTableRows)} rows and {answer.Records.Columns.Count} columns.";
        }
        catch (ChartException e) { return $"Error: {e.Message}"; } // of the type or the place: the window has looked at the numbers
        catch (Exception e) when (e is not OperationCanceledException || !cancellation.IsCancellationRequested) { return $"Error: that did not work ({e.GetType().Name}). Read the document before you go on."; }
    }

    MergeSource? Source(string name, out string problem)
    {
        var all = databases!.Sources();
        var found = all.FirstOrDefault(s => s.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) ?? (all.Count == 1 && string.IsNullOrWhiteSpace(name) ? all[0] : null);
        problem = found != null ? "" : all.Count == 0 ? "There is no database. The user can add one on the Data page, under Sources." : $"Which database? {string.Join(", ", all.Select(s => $"{s.Name} ({s.KindName})"))}";
        return found;
    }

    void InsertTable(DataTable data, Paragraph after)
    {
        var (rows, columns) = Cells(data, MaxTableRows);
        Change(editor.Document, () => Fill(editor.Document, NewTable(editor.Document, after.Range.Start, rows + 1, columns.Count), data, columns));
    }
}
