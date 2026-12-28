using System.Data;
using System.Data.Common;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.VisualBasic.FileIO;
using Npgsql;

namespace Woord.MailMerge;

public enum SourceKind { Csv, SqlServer, PostgreSql, Sqlite, Excel, Xaf }

/// <summary>Where records come from, for a mail merge, a chart or a table. Remembered in the settings.</summary>
public sealed partial record MergeSource
{
    internal static readonly (string Name, SourceKind Kind)[] Kinds =
        [("Text file (CSV)", SourceKind.Csv), ("Excel file", SourceKind.Excel), ("SQL Server", SourceKind.SqlServer), ("PostgreSQL", SourceKind.PostgreSql), ("SQLite", SourceKind.Sqlite), ("XAF application", SourceKind.Xaf)];

    public string Name { get; init; } = "";
    public SourceKind Kind { get; init; } = SourceKind.Csv;
    public string FilePath { get; init; } = "";
    /// <summary>Null: find out which one the file uses.</summary>
    public char? Delimiter { get; init; }
    public bool HasHeader { get; init; } = true;
    /// <summary>Of an Excel file. Empty: the first one.</summary>
    public string Sheet { get; init; } = "";
    public string ConnectionString { get; init; } = "";
    public string Query { get; init; } = "";
    /// <summary>Of an XAF application, as are the next four.</summary>
    public string Address { get; init; } = "";
    public string UserName { get; init; } = "";
    public string Password { get; init; } = "";
    public string Entity { get; init; } = "";
    /// <summary>In OData, see <see cref="XafApi.ReadAsync"/>.</summary>
    public string Filter { get; init; } = "";

    [JsonIgnore] public bool IsFile => Kind is SourceKind.Csv or SourceKind.Excel;
    /// <summary>It understands SQL.</summary>
    [JsonIgnore] public bool IsDatabase => Kind is SourceKind.SqlServer or SourceKind.PostgreSql or SourceKind.Sqlite;
    [JsonIgnore] public bool IsEmpty => string.IsNullOrWhiteSpace(Name + FilePath + ConnectionString + Query + Address + UserName + Password + Entity + Filter);

    /// <summary>The same source with a name: its own, or else that of the file, the entity or the kind of database, with a number when it is taken.</summary>
    public MergeSource Named(IEnumerable<string> taken)
    {
        if (!string.IsNullOrWhiteSpace(Name)) return this;
        var name = IsFile ? Path.GetFileNameWithoutExtension(FilePath).Trim() : Kind == SourceKind.Xaf ? Entity : "";
        if (name.Length == 0) name = Kinds.First(k => k.Kind == Kind).Name;
        var unique = name;
        for (var n = 2; taken.Contains(unique, StringComparer.OrdinalIgnoreCase); n++) unique = $"{name} {n}";
        return this with { Name = unique };
    }

    /// <summary>Reads the records, at most <paramref name="limit"/> of them (for a preview).</summary>
    public async Task<DataTable> LoadAsync(int limit = int.MaxValue, CancellationToken cancellation = default) =>
        Kind switch
        {
            SourceKind.Csv => await Task.Run(() => ReadCsv(limit, cancellation), cancellation),
            SourceKind.Excel => await Task.Run(() => ExcelFile.Read(FilePath, Sheet, HasHeader, limit, cancellation), cancellation),
            SourceKind.Xaf => await Task.Run(async () => { using var xaf = new XafApi(Address, UserName, Password); return await xaf.ReadAsync(Entity, Filter, limit, cancellation); }, cancellation),
            _ => await Task.Run(() => QueryAsync(limit, cancellation), cancellation)
        };

    /// <summary>What an XAF application has to read. Signs in.</summary>
    public Task<List<string>> EntitiesAsync(CancellationToken cancellation = default) =>
        Task.Run(async () => { using var xaf = new XafApi(Address, UserName, Password); return await xaf.EntitiesAsync(cancellation); }, cancellation);

    // ---------------------------------------------------------------- CSV

    DataTable ReadCsv(int limit, CancellationToken cancellation)
    {
        var text = Decode(File.ReadAllBytes(FilePath));
        // Excel's own way to name the separator: a first line like "sep=;"
        var separator = Separator().Match(text);
        char? own = separator.Success ? separator.Groups[1].Value[0] : null;
        text = text[separator.Length..];
        // ponytail: TextFieldParser drops blank lines inside a quoted field; take a CSV package if that ever matters.
        using var parser = new TextFieldParser(new StringReader(text)) { TextFieldType = FieldType.Delimited, TrimWhiteSpace = false };
        parser.SetDelimiters((Delimiter ?? own ?? DetectDelimiter(text)).ToString());

        var table = new DataTable();
        while (!parser.EndOfData && table.Rows.Count < limit)
        {
            cancellation.ThrowIfCancellationRequested();
            string[] fields;
            try { fields = parser.ReadFields() ?? []; }
            catch (MalformedLineException) { throw new InvalidDataException($"Line {parser.ErrorLineNumber} has a quotation mark in the wrong place:\n{Shorten(parser.ErrorLine)}"); }
            if (fields.All(string.IsNullOrWhiteSpace)) continue; // Excel exports empty rows as ;;;

            if (table.Columns.Count == 0 && HasHeader)
            {
                foreach (var name in fields) AddColumn(table, name, typeof(string));
                continue;
            }
            // A longer row than the header still has data worth showing.
            while (table.Columns.Count < fields.Length) AddColumn(table, "", typeof(string));
            table.Rows.Add([.. fields]);
        }
        return table;
    }

    /// <summary>After a quotation mark that is never closed, the "line" is the rest of the file.</summary>
    static string Shorten(string line) => line.Length > 100 ? line[..100] + "..." : line;

    [GeneratedRegex(@"^sep=(.)\r?\n", RegexOptions.IgnoreCase)] private static partial Regex Separator();
    [GeneratedRegex(@"\s+")] private static partial Regex Whitespace();

    /// <summary>UTF-8 (with or without signature), UTF-16 with signature, otherwise the Windows code page Excel writes.</summary>
    internal static string Decode(byte[] bytes)
    {
        if (bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..]) return new StreamReader(new MemoryStream(bytes), detectEncodingFromByteOrderMarks: true).ReadToEnd();
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { return CodePagesEncodingProvider.Instance.GetEncoding(0) is { } ansi and not UTF8Encoding ? ansi.GetString(bytes) : Encoding.Latin1.GetString(bytes); }
    }

    /// <summary>The delimiter that occurs equally often on the first lines, not counting quoted text.</summary>
    internal static char DetectDelimiter(string text)
    {
        char[] candidates = [';', ',', '\t', '|'];
        var lines = new List<int[]> { new int[candidates.Length] };
        var quoted = false;
        foreach (var c in text)
        {
            if (c == '"') quoted = !quoted;
            else if (quoted) continue;
            else if (c == '\n')
            {
                if (lines.Count == 20) break;
                lines.Add(new int[candidates.Length]);
            }
            else if (Array.IndexOf(candidates, c) is >= 0 and var i) lines[^1][i]++;
        }
        lines.RemoveAll(l => l.All(n => n == 0)); // blank last line
        if (lines.Count == 0) return ',';
        return Enumerable.Range(0, candidates.Length)
            .OrderByDescending(i => lines[0][i] > 0 ? lines.Count(l => l[i] == lines[0][i]) : -1)
            .ThenByDescending(i => lines[0][i])
            .Select(i => candidates[i]).First();
    }

    // ---------------------------------------------------------------- databases

    DbConnection Connect(bool readOnly = false)
    {
        switch (Kind)
        {
            case SourceKind.SqlServer: return new SqlConnection(ConnectionString);
            // Without a pool nothing that a query sets stays behind for the next one.
            case SourceKind.PostgreSql: return new NpgsqlConnection(readOnly ? new NpgsqlConnectionStringBuilder(ConnectionString) { Pooling = false }.ToString() : ConnectionString);
            case SourceKind.Sqlite:
                // Just a file name will do, and never create a database by mistyping one.
                var file = ConnectionString.Trim().Trim('"');
                if (!ConnectionString.Contains('=') || File.Exists(file)) return new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = !readOnly }.ToString());
                return new SqliteConnection(readOnly ? new SqliteConnectionStringBuilder(ConnectionString) { Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString() : ConnectionString);
            default: throw new InvalidOperationException($"{Kind} is not a database");
        }
    }

    /// <summary>Tables and views, quoted and ready for a query.</summary>
    public async Task<List<string>> TablesAsync(CancellationToken cancellation = default)
    {
        await using var connection = Connect();
        await connection.OpenAsync(cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText = Kind == SourceKind.Sqlite
            ? "SELECT NULL, name FROM sqlite_master WHERE type IN ('table','view') AND name NOT LIKE 'sqlite_%' ORDER BY name"
            // Capitals work for both: SQL Server may be case-sensitive, PostgreSQL turns them into lower case.
            : "SELECT TABLE_SCHEMA, TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA NOT IN ('pg_catalog', 'information_schema') ORDER BY 1, 2";
        var tables = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellation);
        while (await reader.ReadAsync(cancellation))
            tables.Add(reader.IsDBNull(0) ? Quote(reader.GetString(1)) : $"{Quote(reader.GetString(0))}.{Quote(reader.GetString(1))}");
        return tables;
    }

    string Quote(string name) => Kind == SourceKind.SqlServer ? $"[{name.Replace("]", "]]")}]" : $"\"{name.Replace("\"", "\"\"")}\"";

    async Task<DataTable> QueryAsync(int limit, CancellationToken cancellation)
    {
        await using var connection = Connect();
        await connection.OpenAsync(cancellation);
        // Always rolled back: a merge reads, so a query that changes something by accident changes nothing.
        await using var transaction = await connection.BeginTransactionAsync(cancellation);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = Query;
        command.CommandTimeout = 60;
        await using var reader = await command.ExecuteReaderAsync(cancellation);
        return await Read(reader, limit, command.Cancel, cancellation);
    }

    static async Task<DataTable> Read(DbDataReader reader, int limit, Action cancel, CancellationToken cancellation)
    {
        var table = new DataTable();
        for (var i = 0; i < reader.FieldCount; i++) AddColumn(table, reader.GetName(i), typeof(object));
        var values = new object[reader.FieldCount];
        while (table.Rows.Count < limit && await reader.ReadAsync(cancellation))
        {
            reader.GetValues(values);
            for (var i = 0; i < values.Length; i++) values[i] = Printable(values[i]);
            table.Rows.Add(values);
        }
        if (table.Rows.Count >= limit) cancel(); // do not wait for the rest of a large result
        return table;
    }

    /// <summary>A merge field can only format a DateTime, and prints the time it holds, so that has to be the local one.</summary>
    internal static object Printable(object value) => value switch
    {
        DateOnly date => date.ToDateTime(default),
        DateTimeOffset { Offset.Ticks: 0 } moment => moment.LocalDateTime, // stored as UTC
        DateTimeOffset moment => moment.DateTime,
        DateTime { Kind: DateTimeKind.Utc } moment => moment.ToLocalTime(), // PostgreSQL's timestamptz
        _ => value
    };

    /// <summary>Merge fields go by name, so every column needs a name of its own, on one line.</summary>
    internal static void AddColumn(DataTable table, string name, Type type)
    {
        name = Whitespace().Replace(name, " ").Trim();
        if (name.Length == 0) name = $"Column{table.Columns.Count + 1}";
        var unique = name;
        for (var n = 2; table.Columns.Contains(unique); n++) unique = $"{name}{n}";
        table.Columns.Add(unique, type);
    }
}
