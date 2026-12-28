using System.Data;
using System.Data.Common;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Npgsql;
using SQLitePCL;

namespace Woord.MailMerge;

/// <summary>The query itself is wrong. Found before a record was read, so the message holds nothing from the database but names.</summary>
public sealed class QueryException(string message) : Exception(message);

/// <summary>
/// Queries that a model wrote, maybe after reading a document of someone else. A rollback is not enough for those: COMMIT; DROP TABLE x gets out of
/// the transaction. So here the database itself refuses everything but reading, or for SQL Server, which cannot do that, the parser of Microsoft.
/// </summary>
public sealed partial record MergeSource
{
    const string OnlyReading = "Only one query that reads can run here: a SELECT, or a WITH that ends in one.";

    [JsonIgnore] public string KindName => Kinds.First(k => k.Kind == Kind).Name;

    /// <summary>Runs a query that can only read, and gives at most <paramref name="limit"/> records.</summary>
    public Task<DataTable> AskAsync(string query, int limit, CancellationToken cancellation = default) => Task.Run(async () =>
    {
        if (Kind == SourceKind.SqlServer) CheckSqlServer(query);
        if (Kind == SourceKind.PostgreSql && !Reading().IsMatch(query)) throw new QueryException(OnlyReading); // COPY can write a file on the server
        await using var connection = Connect(readOnly: true);
        try
        {
            await connection.OpenAsync(cancellation);
            return connection switch
            {
                SqliteConnection sqlite => await Ask(sqlite, query, limit, cancellation),
                NpgsqlConnection postgres => await Ask(postgres, query, limit, cancellation),
                _ => await Ask((SqlConnection)connection, query, limit, cancellation)
            };
        }
        catch (DbException) when (cancellation.IsCancellationRequested) { throw new OperationCanceledException(cancellation); }
    }, cancellation);

    static async Task<DataTable> Ask(SqliteConnection connection, string query, int limit, CancellationToken cancellation)
    {
        // Opening for reading is not enough: VACUUM INTO writes a copy of the database, and ATTACH opens another file.
        raw.sqlite3_set_authorizer(connection.Handle, (strdelegate_authorizer)((_, action, _, _, _, _) =>
            action is raw.SQLITE_SELECT or raw.SQLITE_READ or raw.SQLITE_FUNCTION or raw.SQLITE_RECURSIVE ? raw.SQLITE_OK : raw.SQLITE_DENY), null);
        await using var command = connection.CreateCommand();
        command.CommandText = query;
        try { command.Prepare(); }
        catch (SqliteException e) when (e.SqliteErrorCode != raw.SQLITE_AUTH) { throw new QueryException(e.Message); }
        catch (SqliteException) { throw new QueryException(OnlyReading); }
        using var stop = Interrupt(connection, cancellation);
        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellation);
            return await Read(reader, limit, () => { }, cancellation);
        }
        catch (SqliteException e) when (e.SqliteErrorCode == raw.SQLITE_AUTH) { throw new QueryException(OnlyReading); } // VACUUM finds out only now
    }

    /// <summary>Microsoft.Data.Sqlite itself looks at the token only between two records.</summary>
    static CancellationTokenRegistration Interrupt(DbConnection connection, CancellationToken cancellation) =>
        connection is SqliteConnection { Handle: { } handle } ? cancellation.Register(() => raw.sqlite3_interrupt(handle)) : default;

    static async Task<DataTable> Ask(NpgsqlConnection connection, string query, int limit, CancellationToken cancellation)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellation);
        // After the first query nothing can make it a writing transaction again, not even set_config.
        await using (var start = new NpgsqlCommand("SET TRANSACTION READ ONLY; SELECT 1", connection, transaction)) await start.ExecuteNonQueryAsync(cancellation);
        // In a batch Npgsql does not split the text, and the server takes only one statement: no COMMIT.
        await using var batch = new NpgsqlBatch(connection, transaction) { Timeout = 60, BatchCommands = { new NpgsqlBatchCommand(query) } };
        try { await batch.PrepareAsync(cancellation); }
        catch (PostgresException e) when (e.SqlState.StartsWith("42")) { throw new QueryException(e.MessageText); }
        await using var reader = await batch.ExecuteReaderAsync(cancellation);
        return await Read(reader, limit, batch.Cancel, cancellation);
    }

    static async Task<DataTable> Ask(SqlConnection connection, string query, int limit, CancellationToken cancellation)
    {
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellation);
        await using var command = new SqlCommand(query, connection, transaction) { CommandTimeout = 60 };
        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellation);
            return await Read(reader, limit, command.Cancel, cancellation);
        }
        // Syntax, and names that do not exist or are not clear. Other errors can quote a value.
        catch (SqlException e) when (e.Errors.Cast<SqlError>().All(p => p.Number is 102 or 156 or 207 or 208 or 209 or 4104 or 8120)) { throw new QueryException(e.Message); }
    }

    /// <summary>SQL Server has no transaction that only reads.</summary>
    internal static void CheckSqlServer(string query)
    {
        var script = new TSql170Parser(initialQuotedIdentifiers: true).Parse(new StringReader(query), out var errors) as TSqlScript;
        if (errors.Count > 0) throw new QueryException($"Line {errors[0].Line}: {errors[0].Message}");
        if (script is not { Batches: [{ Statements: [SelectStatement { Into: null } select] }] }) throw new QueryException(OnlyReading);
        select.Accept(new Allowed());
    }

    sealed class Allowed : TSqlFragmentVisitor
    {
        // What is allowed, and not what is not: also DELETE ... OUTPUT, OPENROWSET, BULK and OPENQUERY can be in the place of a table.
        public override void Visit(TableReference node)
        {
            if (node is not (NamedTableReference or JoinTableReference or JoinParenthesisTableReference or QueryDerivedTable or InlineDerivedTable or PivotedTableReference or UnpivotedTableReference
                or SchemaObjectFunctionTableReference or GlobalFunctionTableReference or BuiltInFunctionTableReference or OpenJsonTableReference or FullTextTableReference))
                throw new QueryException($"Line {node.StartLine}: only tables, views and functions of the database can be read here.");
        }

        public override void Visit(NextValueForExpression node) => throw new QueryException($"Line {node.StartLine}: NEXT VALUE FOR changes the database.");

        public override void Visit(SchemaObjectName node)
        {
            if (node.ServerIdentifier != null) throw new QueryException($"Line {node.StartLine}: another server cannot be read here.");
        }
    }

    // A comment inside a comment does not match: SQL Server and PostgreSQL read those in another way than this does.
    [GeneratedRegex(@"\A(\s|\(|--[^\r\n]*[\r\n]|/\*((?!/\*|\*/).)*\*/)*(SELECT|WITH|VALUES|TABLE)\b", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Reading();

    /// <summary>Tables and views, quoted and ready for a query, each with its columns and their types.</summary>
    public Task<List<(string Table, string Columns)>> ColumnsAsync(CancellationToken cancellation = default) => Task.Run(async () =>
    {
        await using var connection = Connect(readOnly: true);
        await connection.OpenAsync(cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText = Kind == SourceKind.Sqlite
            ? "SELECT NULL, m.name, p.name, p.type FROM sqlite_master m, pragma_table_info(m.name) p WHERE m.type IN ('table','view') AND m.name NOT LIKE 'sqlite_%' ORDER BY m.name, p.cid"
            : "SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME, DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA NOT IN ('pg_catalog', 'information_schema') ORDER BY TABLE_SCHEMA, TABLE_NAME, ORDINAL_POSITION";
        var columns = new List<(string Table, string Column)>();
        await using var reader = await command.ExecuteReaderAsync(cancellation);
        while (await reader.ReadAsync(cancellation))
        {
            var (table, column) = (Quote(reader.GetString(1)), reader.GetString(2));
            // PostgreSQL turns a name without quotes into lower case.
            var plain = column.Length > 0 && !char.IsDigit(column[0]) && column.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_' || char.IsAsciiLetterUpper(c) && Kind != SourceKind.PostgreSql);
            columns.Add((reader.IsDBNull(0) ? table : $"{Quote(reader.GetString(0))}.{table}", $"{(plain ? column : Quote(column))} {(reader.IsDBNull(3) ? "" : reader.GetString(3))}".Trim()));
        }
        return columns.GroupBy(c => c.Table).Select(t => (t.Key, string.Join(", ", t.Select(c => c.Column)))).ToList();
    }, cancellation);
}
