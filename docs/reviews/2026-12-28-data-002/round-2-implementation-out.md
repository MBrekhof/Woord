### 1. Round 1 Findings (F1–F12)

- **F1:** FIXED — [MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L139-L140) sets `Mode = ReadOnly` and `Pooling = false`, and [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L46-L59) installs `sqlite3_set_authorizer` allowing only `SQLITE_SELECT`, `SQLITE_READ`, `SQLITE_FUNCTION`, and `SQLITE_RECURSIVE`.
- **F2:** FIXED — [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L91-L118) requires one `SelectStatement` with `Into == null`, allowlists safe `TableReference` types, and rejects `NextValueForExpression` and `SchemaObjectName.ServerIdentifier != null` (same-server cross-DB stays allowed per decision).
- **F3:** FIXED — [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L50-L51), [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L73-L74), and [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L88) wrap only prepare/compile-time errors in `QueryException`.
- **F4:** FIXED — [DocumentTools.Query.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Query.cs#L44) and [DocumentTools.Query.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Query.cs#L80) catch tool exceptions and return only `e.GetType().Name` (see Finding 2 for uncancelled `OperationCanceledException`).
- **F5:** FIXED — [QueryForm.cs](file:///C:/Projects/Woord/Woord/Ai/QueryForm.cs#L192-L193) rejects non-scatter charts with duplicate column-0 labels inside `QueryForm`.
- **F6:** FIXED — [Form1.Ai.cs](file:///C:/Projects/Woord/Woord/Form1.Ai.cs#L127-L143) calls `ReloadSettings(tell: false)` on every tool call and keys `namesAllowed` by `(settings.AiProfile?.Name, source.Kind, source.ConnectionString)` (see Finding 3 for Custom profile `BaseUrl`).
- **F7:** FIXED — [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L70-L72) runs `SET TRANSACTION READ ONLY; SELECT 1` before a single parameterless `NpgsqlBatchCommand` with `Pooling = false` ([MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L135)).
- **F8:** FIXED — [MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L140) mutates `new SqliteConnectionStringBuilder(ConnectionString)` to preserve extra settings while forcing `Mode = ReadOnly` and `Pooling = false` (failing closed on `mode=rwc` URIs and read-only WAL per decision).
- **F9:** FIXED — [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L29-L30) removes the first-word check for SQL Server and SQLite, and [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L121) handles `(`, `VALUES`, `TABLE`, comments, and `SELECT*FROM` for PostgreSQL (see Finding 1 for bare `\r`).
- **F10:** FIXED — [QueryForm.cs](file:///C:/Projects/Woord/Woord/Ai/QueryForm.cs#L191-L196) keeps `ChartNumbers.FromRecords`'s `report` and `ChartException` local, and [DocumentTools.Query.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Query.cs#L75-L77) sends only chart number/kind or row and column counts (not column names).
- **F11:** FIXED — [DocumentTools.Query.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Query.cs#L63), [DocumentTools.Query.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Query.cs#L74), and [QueryForm.cs](file:///C:/Projects/Woord/Woord/Ai/QueryForm.cs#L179-L196) check `Place(after, at_end, ...)` before and after `QueryForm` and validate `rows > 0`, `columns <= 63`, and chart fit inside `QueryForm`.
- **F12:** FIXED — [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L63-L64) and [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L126) run `ColumnsAsync` off the UI thread with `readOnly: true` and interrupt SQLite via `sqlite3_interrupt`, while [QueryForm.cs](file:///C:/Projects/Woord/Woord/Ai/QueryForm.cs#L128) and [QueryForm.cs](file:///C:/Projects/Woord/Woord/Ai/QueryForm.cs#L218-L224) run `query.Text` and wire `CloseWhen(cancellation)`.

---

### 2. SQLite

- **Authorizer and what runs after the records:** `command.Prepare()` ([MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L50)) prepares every semicolon-separated statement in `query`. Statements checked at prepare time (`DELETE`, `COMMIT`, `ATTACH`, `PRAGMA`, `CREATE TEMP TABLE`, etc.) fail immediately with `SQLITE_AUTH` -> `QueryException(OnlyReading)`. Statements that only hit the authorizer at step time (`VACUUM` / `VACUUM INTO`) pass `Prepare()` if preceded by a `SELECT`; `reader.DisposeAsync()` drains remaining statements via `NextResult()`, where the still-active authorizer blocks `VACUUM INTO` and `SqliteDataReader.Close()` drops the error (returning the first `SELECT`'s rows, verified in [QueryTests.cs](file:///C:/Projects/Woord/Woord.Tests/QueryTests.cs#L73-L79)). A second `SELECT` (e.g. `SELECT 1; WITH RECURSIVE ...`) also runs during `reader.DisposeAsync()` under the same authorizer and active `Interrupt` registration, with its rows discarded. No write or file creation can occur, though `SELECT 1; VACUUM INTO ...` returns `"1"` instead of `OnlyReading`.
- **Views, virtual tables (`FTS5`, `json_each`), and functions:** None of the read-only forms need any action code beyond `SQLITE_SELECT`, `SQLITE_READ`, `SQLITE_FUNCTION`, and `SQLITE_RECURSIVE`. Views expand to `SELECT`/`READ`/`FUNCTION`/`RECURSIVE`; `json_each` / `json_tree` invoke `SELECT`/`READ`; FTS5 disables `db->xAuth` internally during `xConnect`/`sqlite3_declare_vtab` and uses `SELECT`/`READ`/`FUNCTION` (`bm25`, `highlight`, `snippet`) when queried; internal ephemeral B-trees and materialized CTEs do not trigger `SQLITE_CREATE_TEMP_TABLE`. Only `pragma_*` table-valued functions (`SELECT * FROM pragma_table_info(...)`) trigger `SQLITE_PRAGMA` and are intentionally refused.
- **Lifetime of the delegate:** The lambda at [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L46-L47) is stateless (captures nothing), so C# caches the `strdelegate_authorizer` in a static compiler field for the process lifetime; additionally, `SQLitePCLRaw` pins its hook wrapper via `GCHandle` on the `sqlite3` `SafeHandle` until close, and `Pooling = false` ensures the native handle is closed on disposal.
- **Interrupt after the connection is closed:** Safe. `using var stop = Interrupt(connection, cancellation)` ([MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L54)) is scoped inside `Ask`, whereas `await using var connection` ([MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L31)) is owned by the caller `AskAsync`. `CancellationTokenRegistration.Dispose()` synchronously waits for any concurrently executing `raw.sqlite3_interrupt(handle)` callback to return before `Ask` exits and before `connection.DisposeAsync()` closes the handle.

---

### 3. SQL Server

- **Visitor coverage:** `Allowed` ([MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L100-L118)) overrides `Visit(...)` rather than `ExplicitVisit(...)`, so `TSqlFragmentVisitor`'s generated `ExplicitVisit` methods always chain up to `Visit(TableReference)` for every `TableReference` subclass and call `AcceptChildren(this)`. Consequently, `select.Accept(new Allowed())` reaches `TableReference`s everywhere inside `SelectStatement`: CTEs (`WithCtesAndXmlNamespaces`), scalar subqueries in the `SELECT` list, `ORDER BY`, `WHERE`, `HAVING`, `TOP`, `OFFSET/FETCH`, derived tables, `UNION`/`INTERSECT`/`EXCEPT`, and both sides of `CROSS APPLY`/`OUTER APPLY` (`UnqualifiedJoin : JoinTableReference`).
- **Normal read-only queries refused wrongly:**
  - Unaliased XML `.nodes()` on a schema-qualified table, e.g. `SELECT x.value('.', 'int') FROM dbo.Orders CROSS APPLY dbo.Orders.XmlCol.nodes('/a') AS t(x)`: ScriptDom parses the 4-part call as `SchemaObjectFunctionTableReference` with `ServerIdentifier = "dbo"`, triggering [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L115) (`"another server cannot be read here"`). Aliased `o.XmlCol.nodes(...)` has 3 parts and is accepted.
  - Legacy ODBC join escapes `{ oj a LEFT OUTER JOIN b ON ... }` (`OdbcQualifiedJoinTableReference` inherits directly from `TableReference`, not `JoinTableReference`).
  - Specialized table references omitted from the allowlist: `CHANGETABLE(...)`, `SEMANTICKEYPHRASETABLE`/`SEMANTICSIMILARITYTABLE`, and `PREDICT(...)`. (Multi-statement `DECLARE @x ...; SELECT ...` is intentionally refused per `OnlyReading`.)

---

### 4. PostgreSQL

- **Input where `Reading()` takes very long:** None. In [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L121), the four loop alternatives (`\s`, `\(`, `--[^\n]*\n`, `/\*((?!/\*|\*/).)*\*/`) have pairwise disjoint starting characters and each matches at most one deterministic length from any index (`--` stops at the first `\n`; `/*` forbids inner `/*` and `*/` and stops at the first `*/`), anchored at `\A`. Worst-case time complexity is strictly linear `O(N)`.
- **Input where `Reading()` reads something else than PostgreSQL:**
  - **Bare `\r` in `--` line comments (Finding 1):** PostgreSQL's lexer (`scan.l`) defines `non_newline [^\n\r]`, ending `--` comments at `\r`. `Reading()` uses `--[^\n]*\n`, so `"-- \rCOPY (SELECT 1) TO 'C:\\temp\\out.txt' /*\nSELECT*/"` matches `Reading()` as a comment followed by `SELECT`, whereas PostgreSQL executes `COPY ... TO` inside the `READ ONLY` transaction (currently neutralized on the chat UI path by `QueryForm.cs:40`'s `.ReplaceLineEndings()`, but broken in `MergeSource.AskAsync` directly).
  - **Safe differentials (fail closed or PG syntax error):** Nested block comments `/* a /* b */ c */ SELECT 1` are valid in PostgreSQL and intentionally refused by `Reading()`; Unicode whitespace such as `\u00A0SELECT 1` matches `.NET` `\s` and is rejected as a syntax error by PostgreSQL.

---

### 5. `ListTables`, `AskData`, and `OnUiThread`

- **What the chat hears on every path of `ListTables`** ([DocumentTools.Query.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Query.cs#L22-L45)):
  - No DB sources: `"There is no database. The user can add one on the Data page, under Sources."`
  - Unmatched/ambiguous source: `"Which database? Name (Kind), ..."` (Woord source display names and DB kinds, never connection strings or table names).
  - Consent denied: `"The user does not want you to see the names of the tables. Do not ask again."`
  - Cancelled: throws `OperationCanceledException` (chat stops, nothing sent to provider).
  - Success (`<= 20,000` chars): `"{Name}, a {KindName} database:\n"` + either `"No tables found."` or `"table: col type, ..."` lines (after consent).
  - Success (`> 20,000` chars): header + table names only (truncated at `\n` with `"\n(and more)"` if needed) + `"There are too many to show the columns. Call this again with the tables you need."`
  - Non-`OperationCanceledException` failure: `"Error: the database could not be read ({ExceptionTypeName}). The user can check the connection on the Data page, under Sources."`
- **What the chat hears on every path of `AskData`** ([DocumentTools.Query.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Query.cs#L47-L81)):
  - Empty/unknown source, empty/overlong query, invalid `show_as`, read-only/disabled editor, or invalid `after`/`at_end` place: fixed `"Error: ..."` or `"Which database? ..."` / `"There is no database..."` string.
  - Cancelled while `QueryForm` was open: throws `OperationCanceledException` (nothing sent to provider).
  - User closed `QueryForm`: `"The user closed the window without an answer. Do not try again unless the user asks for it."`
  - User pressed *Let the chat correct it*: `"The query did not run, and the user asks you to correct it. The database says: {answer.Problem}"` (compile/prepare-time `QueryException` only).
  - Editor disposed/read-only/disabled or `Place` lost while `QueryForm` was open: `"Error: ..."` string.
  - Inserted chart: `"Inserted as chart {n}, a {Kind} chart. You do not get to see the numbers."`
  - Inserted table: `"Inserted as a table with {min(rows, 1000)} rows and {cols} columns."`
  - `ChartException` (only from `Kind(show_as)` or `Place` in `Insert`): `"Error: {e.Message}"`.
  - Non-`OperationCanceledException` failure: `"Error: that did not work ({ExceptionTypeName}). Read the document before you go on."`
- **Can an exception get out of them or `OnUiThread`?**
  - `OperationCanceledException` when `cancellation` is cancelled: intended, aborts the chat turn in `ChatPanel`.
  - **Uncancelled `OperationCanceledException` / `TaskCanceledException` (Finding 2):** `when (e is not OperationCanceledException)` lets a driver/internal `TaskCanceledException` escape while `cancellation` is not cancelled; with `IncludeDetailedErrors = true` ([ChatPanel.cs](file:///C:/Projects/Woord/Woord/Ai/ChatPanel.cs#L36)), `FunctionInvokingChatClient` forwards `e.Message` verbatim to the provider.
  - Parameter deserialization errors inside `AIFunctionFactory` (e.g., model passes wrong JSON type for `at_end`) escape `OnUiThread` before entering `ListTables`/`AskData`, containing only the model's own arguments (safe).
  - `control.InvokeAsync` ([DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L444-L449)) throws `ObjectDisposedException`/`InvalidOperationException` if `editor` is disposed without cancelling the chat token (contains no DB values).

---

### 6. `QueryForm`

- **Run / Stop / edit / close ordering:**
  - `Run()` captures `var text = query.Text`, clears previous results (`Forget()`), locks `query.Properties.ReadOnly = true`, and stores `running = cancellation` ([QueryForm.cs](file:///C:/Projects/Woord/Woord/Ai/QueryForm.cs#L126-L135)).
  - `Stop()` clears `running = null`, restores `ReadOnly = false` and `"Run"`, and cancels the CTS ([QueryForm.cs](file:///C:/Projects/Woord/Woord/Ai/QueryForm.cs#L154-L160)); any late completion of the stopped task sees `running != cancellation` and returns without touching state or `Ready()`.
  - Starting a second `Run()` right after `Stop()` creates a new CTS; the first run's late completion sees `running != cancellation` and is discarded.
  - Closing while running (`OnFormClosed`, [QueryForm.cs](file:///C:/Projects/Woord/Woord/Ai/QueryForm.cs#L202-L208)) sets `running = null` and cancels the CTS; late completion sees `IsDisposed || running != cancellation` and exits cleanly before disposing the CTS via `using`.
  - Editing `query.Text` fires `MemoEdit.EditValueChanged` synchronously (`EditValueChangedFiringMode.Default`), calling `Forget()` which clears `records`, `numbers`, `problem`, `grid.DataSource`, `insert.Enabled`, and `correct.Visible`.
- **Can `Insert` ever give records of another query than the one on show?** No: `insert` is disabled before `Run()`, disabled by `Forget()` at the start of `Run()` and on every `EditValueChanged`, `query` is `ReadOnly` throughout `Run()`, and stale completions are dropped via `running != cancellation`. (Minor note: if `grid.DataSource = table` or `view.BestFitColumns()` threw after `records = table`, `Check()` on line 151 would still run on `records`, which is still the current query's `DataTable`.)

---

### 7. Refactoring in `MergeSource.cs` and `DocumentTools.Table.cs`

- **`MergeSource.Connect` ([MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L130-L144)):** For `readOnly: false` (Sources window `TablesAsync`, mail merge/charts `QueryAsync`), SQL Server and PostgreSQL are unchanged; SQLite's condition `!Contains('=') || File.Exists(file)` is De Morgan-equivalent to the prior `Contains('=') && !File.Exists(file)`, and `Pooling = !readOnly` (`true`) matches `SqliteConnectionStringBuilder`'s default.
- **`MergeSource.Read` ([MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L175-L192)):** Extraction preserves exact row reading, `AddColumn`, `Printable`, `limit`, `command.Cancel()` before `reader.DisposeAsync()`, and `await using var reader` lifetime.
- **`DocumentTools.Table.cs` (`Cells`) & `Form1.Data.cs` ([DocumentTools.Table.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Table.cs#L11-L39), [Form1.Data.cs](file:///C:/Projects/Woord/Woord/Form1.Data.cs#L124-L133)):** Moving `MaxTableRows`/`MaxTableColumns` and extracting `Cells` preserves identical behavior for *As Table* (including `InsertTable.CanExecute()` on protected documents and table selections), mail merge, Sources window, and charts.

---

### Findings

#### F1 — SHOULD-FIX — VERIFIED
- **Location:** [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L121)
- **Concrete input:** `"-- \rCOPY (SELECT 1) TO 'C:\\temp\\out.txt' /*\nSELECT*/"` (or `TO PROGRAM '...'`) passed to `MergeSource.AskAsync` on PostgreSQL.
- **Problem:** `--[^\n]*\n` consumes bare `\r` as part of the `--` comment up to `\n` and matches `SELECT\b` inside the trailing block comment, returning `true`. PostgreSQL's lexer (`scan.l`, `non_newline [^\n\r]`) terminates `--` at `\r` and executes `COPY ... TO` inside the `READ ONLY` transaction (which PostgreSQL allows because `COPY TO` only reads from tables). Mitigated on the current chat UI path by `QueryForm.cs:40` (`.ReplaceLineEndings()` converts `\r` to `\r\n`), but `MergeSource.AskAsync` is a `public` security boundary.
- **Fix:** Change `--[^\n]*\n` to `--[^\r\n]*[\r\n]` in [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L121) and add a test case in [QueryTests.cs](file:///C:/Projects/Woord/Woord.Tests/QueryTests.cs#L132-L148).

#### F2 — SHOULD-FIX — VERIFIED
- **Location:** [DocumentTools.Query.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Query.cs#L44), [DocumentTools.Query.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Query.cs#L80)
- **Concrete input:** Any internal `TaskCanceledException` / `OperationCanceledException` thrown inside `ListTables` or `AskData` (e.g., an internal driver/helper timeout) while the chat's `cancellation` token is *not* cancelled.
- **Problem:** `catch (Exception e) when (e is not OperationCanceledException)` lets an uncancelled `OperationCanceledException` escape `ListTables`/`AskData` and `OnUiThread` into `FunctionInvokingChatClient`, which (because [ChatPanel.cs](file:///C:/Projects/Woord/Woord/Ai/ChatPanel.cs#L36) sets `IncludeDetailedErrors = true`) sends `e.Message` verbatim to the model provider.
- **Fix:** Change both catch filters to `catch (Exception e) when (e is not OperationCanceledException || !cancellation.IsCancellationRequested)`.

#### F3 — SHOULD-FIX — VERIFIED
- **Location:** [Form1.Ai.cs](file:///C:/Projects/Woord/Woord/Form1.Ai.cs#L127), [Form1.Ai.cs](file:///C:/Projects/Woord/Woord/Form1.Ai.cs#L137), [AiProfile.cs](file:///C:/Projects/Woord/Woord/Ai/AiProfile.cs#L10)
- **Concrete input:** User approves `list_tables` for a Custom ("Own server") profile pointing to `http://localhost:11434/v1` (`AiProfile.Name` = `"llama3 (Own server)"`), then changes `BaseUrl` on that profile (in this or another window) to `https://remote.example.com/v1` with the same model name.
- **Problem:** `AiProfile.Name` omits `BaseUrl`, so `namesAllowed.Contains((settings.AiProfile?.Name, source.Kind, source.ConnectionString))` still returns `true` and sends table/column names to the new remote server without asking.
- **Fix:** Include `settings.AiProfile?.BaseUrl` in the `namesAllowed` tuple in [Form1.Ai.cs](file:///C:/Projects/Woord/Woord/Form1.Ai.cs#L127) and [Form1.Ai.cs](file:///C:/Projects/Woord/Woord/Form1.Ai.cs#L137).

---

### 8. Assumptions the Change Depends On

1. **PostgreSQL live behavior (`Npgsql` 10.0.4 + PostgreSQL):** Single parameterless `NpgsqlBatchCommand` rejects multi-statement input, `SET TRANSACTION READ ONLY; SELECT 1` blocks `set_config('transaction_read_only', 'off', true)` and all writes/locks, `batch.PrepareAsync()` never evaluates row values (e.g., `customer_name::regclass` fails at `ExecuteReaderAsync`, not `PrepareAsync`), and `INFORMATION_SCHEMA.COLUMNS` + uppercase column quoting ([MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L140)) works as expected.
   - *Proving test:* **None exists** in `Woord.Tests` ([QueryTests.cs](file:///C:/Projects/Woord/Woord.Tests/QueryTests.cs#L132-L148) only tests `Reading()` against closed port `127.0.0.1:1`; most write blocks were measured manually on PostgreSQL 17.7, while `::regclass` at `PrepareAsync` and `ColumnsAsync` were not listed).
2. **SQL Server live behavior (`Microsoft.Data.SqlClient` 7.1.2 + SQL Server):** Connection uses `QUOTED_IDENTIFIER ON` matching `TSql170Parser(initialQuotedIdentifiers: true)`, the 7 allowlisted `SqlError.Number` values ([MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L88)) never occur at execution time with a record value, uncommitted transactions roll back cleanly, and `ColumnsAsync` returns the expected schema.
   - *Proving test:* **None exists** in `Woord.Tests` ([QueryTests.cs](file:///C:/Projects/Woord/Woord.Tests/QueryTests.cs#L100-L130) tests `CheckSqlServer` offline only; live queries were measured manually on SQL Server 2025 LocalDB).
3. **SQLite authorizer on virtual tables (`FTS5`, `json_each`) and across GC:** Only `SQLITE_SELECT`, `SQLITE_READ`, `SQLITE_FUNCTION`, and `SQLITE_RECURSIVE` are needed, and `raw.sqlite3_set_authorizer` always succeeds and stays pinned across GC.
   - *Proving test:* Views, recursive CTEs, and write/file blocks are proved by [QueryTests.cs](file:///C:/Projects/Woord/Woord.Tests/QueryTests.cs#L41-L79); **none exists** for FTS5, `json_each`, or `GC.Collect()` between `Prepare()` and `ExecuteReaderAsync()`.
4. **SQLite `ColumnsAsync` (`pragma_table_info`) on real databases:** Assumes no broken view or unavailable virtual table module fails the whole `sqlite_master` join.
   - *Proving test:* Plain table and valid view are proved by [QueryTests.cs](file:///C:/Projects/Woord/Woord.Tests/QueryTests.cs#L153-L156); **none exists** for virtual tables or broken views.
5. **Consent keying and cross-window reload in `Form1.Ai.cs`:** Reloading `settings.json` on every tool call and keying `namesAllowed` by `(Name, Kind, ConnectionString)` re-prompts when another window changes a source's connection or active profile.
   - *Proving test:* **None exists** ([QueryTests.cs](file:///C:/Projects/Woord/Woord.Tests/QueryTests.cs#L151) stubs `Databases` directly and never exercises [Form1.Ai.cs](file:///C:/Projects/Woord/Woord/Form1.Ai.cs#L127-L143)).
6. **`QueryForm.Ask` / `CloseWhen(cancellation)` and editor changes while `QueryForm` is open:** External cancellation (Stop/shutdown) closes modal `QueryForm`, and `AskData` handles an editor becoming disposed/read-only or losing its `after` target while `QueryForm` was open.
   - *Proving test:* **None exists** ([QueryTests.cs](file:///C:/Projects/Woord/Woord.Tests/QueryTests.cs#L204-L214) uses non-modal `form.Show()` and never tests `QueryForm.Ask`, `CloseWhen`, or mid-dialog document changes).
7. **PostgreSQL `Reading()` regex parity with PostgreSQL's lexer:** Assumes `Reading()` rejects every non-read-only command PostgreSQL accepts in a `READ ONLY` transaction.
   - *Proving test:* Partially covered by [QueryTests.cs](file:///C:/Projects/Woord/Woord.Tests/QueryTests.cs#L132-L148); **none exists** for bare `\r` in `--` comments (disproved — see Finding 1).

BLOCKING: 0, SHOULD-FIX: 3, ACCEPTED-RISK: 0
