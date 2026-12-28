# DATA-002: ask your data

Approved by Martin on 2026-12-27: "How many orders per region this year?" The chat writes the query for a source of the Data page, the user reads it and presses Run, and
the answer becomes a table or a chart in the document. Nothing runs before Run. The provider of the model sees names of columns, not rows.

To settle, says the card: how to make sure that a query only reads, and whether names of tables and columns may go to the provider without asking.

## Change

**`list_tables`** (tool of the chat): the tables and views of a database source with their columns and types. Without a source: the names of the sources that are a
database, or that one when there is only one. The first time for a source Woord asks: *The chat wants to know which tables and columns Shop has. Their names go to
[model]. No records go there.* Allow counts until this Woord window closes. More than 20,000 characters: only the names of the tables, and the chat asks for the
columns of the ones it needs.

**`ask_data`** (tool of the chat): source, query, and what it becomes: `table`, or a type of chart with a title; and the place, as with the other tools. It opens a
window (`QueryForm`) with the name of the source, the query, which the user can change, and *Run*. After Run the records show in a grid, and *Insert* puts them in the
document. A table: at most 1,000 rows, as *As Table*. A chart: the first column has the groups, the others the numbers, through `ChartNumbers.FromRecords` with `none`.
When that does not work, the window says why, and stays.

**What the chat hears**: inserted, with the number of rows and the names of the columns; or that the user closed the window. Never a value. The text of a database error can
hold one (*Conversion failed when converting 'Jansen'*), so that stays in the window. Only an error about the query itself (syntax, or a name that does not
exist) may go back, and only when the user presses *Let the chat correct it*: SQLite error 1, SQLSTATE class 42 of PostgreSQL, and of SQL Server 102, 156, 207, 208,
209, 4104, 8120.

**The records of the window stay as they are.** The answer to a question is not the list for the mail merge.

## Only reading

Built differently after the review: see D19 in `docs/design.md`. This was the first idea.

Now every query runs in a transaction that is always rolled back. That is enough against a mistake of the user, but not against a text that a model wrote after
reading a document of someone else: `COMMIT; DROP TABLE x` gets out of the transaction. For queries of the chat, also when the user has changed them (`LoadAsync` of `MergeSource`
gets a `readOnly` parameter):

| Database | Who refuses | How |
|---|---|---|
| All | Woord | The query starts, after comments, with SELECT or WITH |
| SQLite | the engine | The file is opened with `Mode=ReadOnly`, whatever the connection string says. That counts for files that are attached too |
| PostgreSQL | the server | `SET TRANSACTION READ ONLY` as the first command, and the query as the one command of an `NpgsqlBatch`: the server takes only one statement then, so there is no COMMIT |
| SQL Server | Woord | It has no reading transaction. Parse with Microsoft's own parser (`Microsoft.SqlServer.TransactSql.ScriptDom`, MIT, a new package): one batch with one SELECT, without INTO, and without OPENROWSET, OPENQUERY or OPENDATASOURCE |

What stays possible: a function in the database that does something by itself (`pg_terminate_backend`, `dblink`), when the account may use it. The user reads the query first,
and an account with only reading rights prevents it. The window says so in one line, and so does the README.

The query is shown as the approval window of MCP shows its arguments: characters that cannot be seen are written out as `\uXXXX`.

## Tests

- Reading: for each kind what is refused and what is not: two statements, a comment in front, WITH ... DELETE, SELECT INTO, `;` at the end, COPY, a semicolon in a text. SQLite for real, with
  a connection string that asks for ReadWriteCreate, and ATTACH. PostgreSQL and SQL Server for real when a container can run on this machine; otherwise that is written down as not tested.
- The chat gets no value: rows, an error that quotes a value, a chart that cannot be made.
- The question about the names: refused, allowed once per source, Stop.
- The window: nothing runs before Run, Stop, a query that the user changed, no records, 1,000 rows, a chart with text where numbers should be.
- One undo step; the records of the mail merge are unchanged; *Track Edits* marks the table and the chart.
- By hand in two skins with a scripted model.

## Choices of Claude, for a veto

- Woord asks once per source before names of tables and columns go to the provider. The other way is to send them without asking, as the names of the columns of loaded data now.
- Only databases. For a CSV or Excel file `insert_data_chart` already counts and adds up.
- A new package for SQL Server, because a home-made check of SQL is a check that can be fooled.
- No *Save as source*: copying the query into the Sources window does that.
