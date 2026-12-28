# Round 1, plan: decisions

Reviewer: Gemini (agy), conversation `27590632-9296-487d-aee5-8eaa40a6037c`. 543 s, one run. Input 140,206 tokens (another 1,266,996 cached),
output 60,879. Not priced by the tool.

Result: 6 / 6 / 2 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| F1 SQLite: after a COMMIT, `VACUUM INTO` copies the database also when it is opened for reading; ATTACH opens other files | TAKEN, simpler | An authorizer of SQLite that allows only selecting, reading, functions and recursion. COMMIT, VACUUM, ATTACH and PRAGMA are then refused while the query is compiled, so more statements in one text do no harm. No pool | `MergeSource.Ask.cs` |
| F2 SQL Server: changes inside a SELECT, NEXT VALUE FOR, files through BULK, linked servers | TAKEN | A list of the kinds of tables that are allowed instead of a list of what is not. Another database on the same server stays allowed: the account decides that, and the user sees it | `MergeSource.Ask.cs` |
| F3 A database error can hold a value of a record | TAKEN | Only what fails while the query is compiled can go to the chat: `Prepare` first for SQLite and PostgreSQL, and all errors in the list for SQL Server | `QueryException` |
| F4 An exception of a tool goes to the provider as it is | TAKEN | | `DocumentTools.Query.cs` |
| F5 A chart of rows that are not grouped shows the same name several times | TAKEN | Refused in the window | `QueryForm` |
| F6 The same name, but another database since the user allowed it | TAKEN | Allowing goes by model, kind and connection. The settings are read again at every call | `Form1.Ai.cs` |
| F7 PostgreSQL: a `set_config` as the first query; Npgsql untested | TAKEN | `SELECT 1` right after `SET TRANSACTION READ ONLY`, and tried on a real server | `MergeSource.Ask.cs` |
| F8 SQLite settings in the connection string | TAKEN in part | The other settings stay. A `file:` address with `mode=rwc` gives an error: rare, and an error is safe. WAL as well | `Connect` |
| F9 The first word | TAKEN in part | Only for PostgreSQL, where it stops COPY; the other two do not need it. A comment inside a comment is refused: read in another way than the server does, it could hide something | `MergeSource.Ask.cs` |
| F10 The report about the numbers says things about values | TAKEN | The chat gets the number of rows and columns. Not even the names of the columns, because `SELECT *` would give them without asking | `DocumentTools.Query.cs` |
| F11 A table: place, 63 columns, no rows | TAKEN | Checked in the window, right after Run | `QueryForm` |
| F12 Freezing, stopping, closing | TAKEN in part | Stop interrupts SQLite. The question about the names is an ordinary message box: it does not close by itself when Windows shuts down | `MergeSource`, `QueryForm` |
| F13 Functions that do something | ACCEPTED-RISK | The user reads the query, and the window says it | |
| F14 The number of rows tells something | ACCEPTED-RISK | | |

Added while building: the window says that the answer becomes part of the document once it is inserted, and that the chat can read the document.
