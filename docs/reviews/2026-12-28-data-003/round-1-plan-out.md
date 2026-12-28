### 1. Earlier round
none.

---

### 2. The address, the redirects and the next link

- **[BLOCKING] Base path without a trailing slash sends password and token to the root application** — [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L28-L33)
  - *Input*: `Address = "https://intranet.corp/hr"` or `"https://intranet.corp/hr/swagger/index.html"` (stripped to `"https://intranet.corp/hr"` without a trailing `/`). Per RFC 3986, `new Uri(new Uri("https://intranet.corp/hr"), "api/Authentication/Authenticate")` (and `HttpClient.BaseAddress`) drops `/hr` and posts the password — and later sends the Bearer token — to `https://intranet.corp/api/Authentication/Authenticate`, a different application on the same host.
  - *Fix*: Always normalize the base URI path to end with `/` before resolving `api/Authentication/Authenticate` and `api/odata/...`, and assert every outbound request URI starts with the normalized base URI.
  - *Status*: **VERIFIED**

- **[BLOCKING] Unvalidated `Entity` name/URL from `GET api/odata` or `settings.json` can send the Bearer token to another server** — [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L13) and [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L33)
  - *Input*: An OData service document returns `{"name": "Employee", "kind": "EntitySet", "url": "https://evil.com/steal"}` (OData 4.0 permits absolute `url` values) or `{"name": "//evil.com/steal", "kind": "EntitySet"}`, or `settings.json` contains `Entity = "../../other/steal"`. Calling `new Uri(odataBaseUri, entity)` resolves `"//evil.com/steal"` or `"https://evil.com/steal"` to `evil.com` and sends `Authorization: Bearer <token>` there; `..` segments escape `/api/odata/`.
  - *Fix*: Read `name` (never `url`), reject empty names or names containing `/`, `\`, `?`, `#`, or `..`, encode with `Uri.EscapeDataString(entity)`, and assert the constructed URI has the exact same scheme, host, port, and `/api/odata/` prefix as the base URI.
  - *Status*: **VERIFIED**

- **[BLOCKING] Following only the query of `@odata.nextLink` silently reads wrong or doubled records when the path changes** — [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L33-L34)
  - *Input*: Page 1 is `GET https://hr.corp/api/odata/Employee?$filter=Active%20eq%20true`. Server answers with 50 records and `"@odata.nextLink": "https://hr.corp/api/odata/Employee/page/2"` (opaque path-based paging, empty query) or `.../page/2?size=50`. Taking only the query sends `GET https://hr.corp/api/odata/Employee` (silently dropping `$filter`) or `?size=50`: because this query differs from page 1's query, "the same link twice" does not fire on page 2, and if the unfiltered response fits in one page, Woord finishes with no error and silently merges filtered page 1 with all unfiltered records. If the loop checks raw `nextLink` strings instead of the effective query, `page/2`, `page/3`, ... duplicate page 1 indefinitely. Also note that relative next links (`Employee?$skip=100` or `?$skip=100`) fail `UriKind.Absolute`.
  - *Fix*: Resolve `nextLink` against the current request URI (`new Uri(currentUri, nextLink)`), require its `AbsolutePath` to end with `/api/odata/<Entity>` (case-insensitive) and its `Query` to be non-empty (otherwise fail with an error), track the effective query string (seeded with page 1's query) in the seen set, and enforce a page/response cap (like [Openverse.cs](file:///C:/Projects/Woord/Woord/Photos/Openverse.cs#L38)).
  - *Status*: **VERIFIED**

- **[BLOCKING] Password or token can leak into error messages via userinfo password or uncapped 401 body** — [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L28) and [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L41-L42)
  - *Input*: (1) `Address = "https://alice:Secret123@hr.corp/hr?key=xyz"` — the plan says "a query and a user name in the address are taken off", omitting the userinfo `:password` and `#fragment`; if only `UserName` is cleared or raw `source.Address` is placed in error messages, `Secret123` leaks into the UI. (2) On 401, the plan shows "the text of the server" with no length cap, content-type check, control/bidi stripping, or secret check (unlike 400's 500-char `error.message`); a misconfigured reverse proxy or wrong endpoint returning 401 can echo the request body (password), `Authorization` header (token), or a large HTML page.
  - *Fix*: Strip `UserName`, `Password`, `Query`, and `Fragment` via `UriBuilder` and use only the cleaned URI in every error message; cap and sanitize 401 (and redirect `Location`) text like [Openverse.cs](file:///C:/Projects/Woord/Woord/Photos/Openverse.cs#L79-L85), accept only plain text/JSON on 401, and omit the server text if it contains the password or token.
  - *Status*: **VERIFIED**

- **[SHOULD-FIX] `Filter` option encoding breaks string literals containing `&`, and preview `$top` fallback needs token reuse and streaming** — [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L35-L36)
  - *Input*: (1) `Filter = "$filter=Name eq 'R&D'&$select=Name"` — naive splitting on `&` to encode option values breaks `'R&D'` into invalid options. (2) `Filter = "$filter=Active eq true&$top=20"` in Preview — appending `&$top=100` produces duplicate `$top` (HTTP 400 in ASP.NET Core OData); retrying "without it" must not drop the user's `$top=20` and must reuse the token from the same `LoadAsync` (never a second login). (3) On a server that refuses `$top=100` and returns 100k rows, `JsonDocument.Parse` buffers the whole stream instead of "reads no more than it needs".
  - *Fix*: Split options on `&` only outside single-quoted OData string literals (respecting `''` escapes); omit preview's `$top` if `$top` is already present in `Filter`; reuse the bearer token on the 400 retry; read with `HttpCompletionOption.ResponseHeadersRead` (as in [Openverse.cs](file:///C:/Projects/Woord/Woord/Photos/Openverse.cs#L112)) and stream items up to `limit` with `Utf8JsonReader` plus a byte cap.
  - *Status*: **VERIFIED**

---

### 3. Turning JSON into columns and values

How consumers treat `DataTable` values:
- `long`: right-aligned & formatted in [DocumentTools.Table.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Table.cs#L61-L76); converted to `double` in [ChartNumbers.cs](file:///C:/Projects/Woord/Woord/Ai/ChartNumbers.cs#L150); converted via `Exact(Convert.ToDecimal(value))` (>15 digits -> text) in [ExcelFile.cs](file:///C:/Projects/Woord/Woord/MailMerge/ExcelFile.cs#L188-L198); formatted with `$"{value}"` in [MergeOutput.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeOutput.cs#L90).
- `decimal`: same in `Table` and `ExcelFile.Write`; in [ChartNumbers.cs](file:///C:/Projects/Woord/Woord/Ai/ChartNumbers.cs#L181), `decimal.ToString("G29", culture)` preserves trailing zeros in .NET (`10.00m` -> `"10.00"`, unlike `10L` -> `"10"`).
- `double`: written directly as numeric cell (or text if non-finite) in [ExcelFile.cs](file:///C:/Projects/Woord/Woord/MailMerge/ExcelFile.cs#L187-L190); finite-checked in [ChartNumbers.cs](file:///C:/Projects/Woord/Woord/Ai/ChartNumbers.cs#L150-L152).
- `DateTime`: formatted with locale (`"d"`/`"g"`/`"G"`) in [DocumentTools.Table.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Table.cs#L63) and [ChartNumbers.cs](file:///C:/Projects/Woord/Woord/Ai/ChartNumbers.cs#L159-L179), `yyyy-MM-dd` in [MergeOutput.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeOutput.cs#L90), locale in Mail Merge via [Form1.MailMerge.cs](file:///C:/Projects/Woord/Woord/Form1.MailMerge.cs#L38), and date cell (>= 1900) or text (< 1900) in [ExcelFile.cs](file:///C:/Projects/Woord/Woord/MailMerge/ExcelFile.cs#L161-L185).
- Empty values: must be `DBNull.Value` (not `""`), because [ExcelFile.cs](file:///C:/Projects/Woord/Woord/MailMerge/ExcelFile.cs#L162) checks `is not DBNull` for date column formatting, and `GridView` sorting throws if `""` (`string`) is mixed with `long`/`decimal`/`DateTime` in a `typeof(object)` column.

Findings:

- **[BLOCKING] Small `double` values silently underflow to `0`, and mixed `long`/`decimal`/`double` in one column breaks sorting and chart grouping** — [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L38), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L75), [ChartNumbers.cs](file:///C:/Projects/Woord/Woord/Ai/ChartNumbers.cs#L181), [DocumentTools.Table.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Table.cs#L63)
  - *Input*: (1) `{"value": [{"Name": "A", "Tolerance": 1e-30}]}` — in `System.Text.Json`, `JsonElement.TryGetDecimal(out var d)` returns `true` with `d == 0m` for non-zero numbers smaller than `5e-29`, silently turning `1e-30` into `0` instead of `double`. (2) `{"value": [{"Name": "A", "Amount": 10}, {"Name": "B", "Amount": 10.00}, {"Name": "C", "Amount": 10.50}]}` (standard EF Core/XPO `decimal` or `double` column) — per-value typing puts `10L` (`Int64`) and `10.00m`/`10.50m` (`Decimal`) in the same `typeof(object)` column. Clicking the column header in `DataSourceForm`'s `GridView` compares `Int64` with `Decimal` and throws `ArgumentException`; in `ChartNumbers.LabelsOf`, `10L` becomes `"10"` while `10.00m` becomes `"10.00"` (two separate groups); `DocumentTools.Table` formats `"10"` alongside `"10.00"`.
  - *Fix*: Only accept `TryGetDecimal` when `d != 0m` or `TryGetDouble(out var dbl) && dbl == 0` (otherwise use `double`). Unify each numeric column across all rows to one CLR type (`long` if every filled value is `long`; else `decimal` if all fit without underflow; else `double`). Store all empty/missing/year-1 values as `DBNull.Value`.
  - *Status*: **VERIFIED**

- **[BLOCKING] Expanded collections with server-driven paging (`<Collection>@odata.nextLink`) silently report a truncated count** — [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L37)
  - *Input*: `$expand=Tasks` on an XAF server with paging returns `{"FullName": "Sam", "Tasks": [/* 50 items */], "Tasks@odata.nextLink": "https://hr.corp/api/odata/Employee(1)/Tasks?$skip=50"}`. Because "Names with `@` or `#` are not fields", `Tasks@odata.nextLink` is silently discarded and the `Tasks` column holds `50` instead of the real count without telling the user.
  - *Fix*: Inspect `<prop>@odata.nextLink` / `<prop>@nextLink` when counting arrays; if present, use `<prop>@odata.count` if returned, otherwise mark as incomplete (e.g., `"{count}+"` as text) or error rather than emitting a silently wrong integer.
  - *Status*: **VERIFIED**

- **[SHOULD-FIX] Multi-level `$expand` and case-insensitive column collisions misplace or lose values** — [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L37) and [MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L198-L204)
  - *Input*: (1) `$expand=Department($expand=Office)` where record 1 has `{"Department": {"Title": "Dev", "Office": null}}` and record 2 has `{"Department": {"Title": "Sales", "Office": {"City": "Delft"}}}` — single-level flattening leaves `Office` as raw JSON text or keeps a stale empty `Department Office` column. (2) Two properties that collide case-insensitively in `DataTable` (e.g., OData open type / `$compute` alias `status` and `Status`): `MergeSource.AddColumn` deduplicates to `Status` and `Status2`, so writing values by raw JSON key into `row[name]` overwrites `Status` instead of filling `Status2`.
  - *Fix*: Flatten nested JSON objects recursively (dropping any ancestor null-placeholder column like `Department Office`) and map each distinct flattened path to its `DataColumn` index rather than looking up by raw JSON property name.
  - *Status*: **VERIFIED**

- **[SHOULD-FIX] `DateOnly` (`Edm.Date`) and year-1 dates with positive offset fail OData date detection** — [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L17-L18) and [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L38)
  - *Input*: (1) An EF Core .NET 10 `DateOnly` property serializes as `"2026-12-31"` (`Edm.Date`, no `T` or offset); if only `DateTimeOffset` syntax is matched, it stays raw text and loses date formatting in Mail Merge, Tables, Charts, and Excel. (2) A row with `"0001-01-01T00:00:00+01:00"` fails `DateTimeOffset.TryParse` (UTC instant `< DateTimeOffset.MinValue`), forcing the entire column back to ISO text strings. (3) An all-null column must not vacuously match `.All(IsDate)`.
  - *Fix*: Validate both `Edm.Date` (`YYYY-MM-DD`) and `Edm.DateTimeOffset` (`YYYY-MM-DDTHH:MM:SS(.fffffff)?(Z|[+-]HH:MM)`), parse the written date/time part directly into `DateTime` (`DateTimeKind.Unspecified`) so year 1 becomes `DBNull.Value` without calling `DateTimeOffset.TryParse` on year 1, and require at least one filled date value.
  - *Status*: **ASSUMPTION** (`DateOnly` and `0001-01-01+01:00` were not measured on MainDemo; `DateTimeOffset.TryParse` failure on `0001-01-01T00:00:00+01:00` is verified).

- **[ACCEPTED-RISK] `byte[]` (`Edm.Binary`) arrives as a base64 string and fails `As Workbook` above 32,767 chars** — [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L19), [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L38), [ExcelFile.cs](file:///C:/Projects/Woord/Woord/MailMerge/ExcelFile.cs#L183-L191)
  - *Input*: An XAF entity with a direct `byte[] Photo` or `MediaData` property (>24 KB) serializes as a >32,767-char base64 string. Unlike SQL sources (where `ExcelFile.cs:183` turns `byte[]` into `DBNull.Value`), JSON without `$metadata` cannot distinguish `Edm.Binary` from `Edm.String`, so `ExcelFile.Write` throws `InvalidDataException` ("cell has room for 32767").
  - *Fix*: Document using `$select` to omit binary fields, or fetch `$metadata` to map `Edm.Binary` to `DBNull.Value`/`byte[]` if binary entities become common.
  - *Status*: **VERIFIED**

---

### 4. The window (`DataSourceForm`)

Existing behaviours in [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs) that break with a third panel whose entity list needs a login:

- **[BLOCKING] `MergeSource.IsEmpty` silently deletes unnamed XAF sources on `Save`** — [MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L33), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L232), [2026-12-28-xaf-source.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-xaf-source.md#L23-L24)
  - *Input*: User adds an XAF source, leaves `Name` empty (expecting it to be named after `Entity`), fills `Address`, `UserName`, `Password`, `Entity`, `Filter`, and clicks `Save` (or selects another source and clicks `Use this data`). `IsEmpty` only checks `Name + FilePath + ConnectionString + Query` -> returns `true` -> `Accept()` deletes the source silently.
  - *Fix*: Update `MergeSource.IsEmpty` to include `Address + UserName + Password + Entity + Filter`.
  - *Status*: **VERIFIED**

- **[BLOCKING] `Choice()` and `Add()` persist and copy hidden XAF `Password` onto non-XAF sources (and `Choice()` trims text boxes)** — [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L200-L206), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L241-L251), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L253-L273)
  - *Input*: (1) User configures an XAF source (`Password = "Secret123"`), switches `Kind` to `CSV` (`ShowKind` hides `xafPanel` without clearing its boxes), and saves or clicks `Add`. Because `Choice()` reads all controls regardless of `Kind` and `Add()` copies unconditionally (as it currently does for `ConnectionString`), `"Secret123"` is saved on the CSV source in `settings.json` and copied onto every newly added source. (2) Following `Choice()`'s `.Trim()` pattern on `password.Text` silently strips leading/trailing spaces from valid passwords.
  - *Fix*: In `Choice()`, clear XAF fields when `Kind != SourceKind.Xaf` (and DB fields when `!IsDatabase`), and do not `.Trim()` `password.Text`; in `Add()`, copy `Address`/`UserName`/`Password` only when `current.Kind == SourceKind.Xaf` and `ConnectionString` only when `current.IsDatabase`.
  - *Status*: **VERIFIED**

- **[BLOCKING] `SetEnabled` (used by `Run` and `ShowCurrent`) omits `xafPanel`, allowing mid-request edits and mismatched records** — [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L131-L143), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L315-L344)
  - *Input*: While `Run` is awaiting an XAF server (up to 100s) for `Preview` or `Use this data`, `SetEnabled(false)` disables `list`, `top`, `filePanel`, and `databasePanel`, leaving `xafPanel` enabled. Editing `Entity`, `Filter`, or `Address` mid-flight stores the new values in `Sources[i]` while the in-flight response fills the grid (or `ok.Click` loads the old `choice`'s records alongside the newly saved `Sources[i]`). When the last source is removed (`Current == null`), `xafPanel` also stays enabled.
  - *Fix*: Add `xafPanel` to the `enabled && Current != null` array in `SetEnabled(bool enabled)`.
  - *Status*: **VERIFIED**

- **[SHOULD-FIX] Copying the `sheets` pattern (`QueryPopUp`, `EditValueChanged`, `Preview`, `ShowCurrent`, `ShowKind`) causes double login, broken re-selection, stale entity lists, and missing `http://` warning** — [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L65-L95), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L122-L129), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L171-L188), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L253-L279), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L308)
  - *Inputs*:
    1. *List of sheets / `Preview` (line 308)*: Copying `if (... && items.Count == 0) await FillEntities(cancellation)` into `Preview()` performs **two logins** on one Preview click (`LoadAsync` + `FillEntities`).
    2. *List of sheets / `Store` (lines 104, 122)*: Unlike `ClearSheets()` (which clears both `Items` and `EditValue`), changing `Address`/`UserName`/`Password` clears only `Items` and keeps `EditValue = "Employee"`. When the user opens the dropdown and picks `"Employee"` again, neither `EditValueChanged` nor `SelectedIndexChanged` fires (the latter already snapped during `Items.AddRange` while `busy == true`), so no preview runs.
    3. *`ShowKind` (lines 256–272) & `layout` (lines 65–95)*: Two-way `(fromFile, !fromFile)` shows `databasePanel` for `Xaf`; `layout` needs 7 rows (`SetRowSpan(list, 6)`, `listButtons` at row 6). Failing to clear `entities.Properties.Items` in `ShowKind()` leaves Source A's entities cached when switching to XAF Source B (skipping login and showing Source A's entities).
    4. *`ShowCurrent` (lines 171–188)*: `entities.EditValue = source.Entity` must be set *after* `ShowKind()` (like `sheets.EditValue` on line 184) or `ShowKind()` wipes it; the `http://` warning must live in a dedicated label (not `status`, which `ShowKind()`/`Run()` overwrite) and be updated in `ShowCurrent()` (since `showing == true` suppresses `EditValueChanged`).
    5. *`QueryPopUp` (lines 123–129)*: If login succeeds with 0 entities, returning `""` leaves status blank and opens no popup (inviting another click/login); guard `ShowPopup()` with `!IsDisposed && !closing.IsCancellationRequested`.
  - *Fix*: Do not call `FillEntities` in `Preview()`; trigger `Preview()` from `entities.CloseUp` (`e.CloseMode == PopupCloseMode.Normal && e.AcceptValue`); clear `entities.Properties.Items` in `ShowKind()` and restore `entities.EditValue` after `ShowKind()` in `ShowCurrent()`; add a dedicated `http://` warning label updated in `ShowCurrent()` and `address.EditValueChanged`; show `"No entities found."` when `Items.Count == 0`; guard `ShowPopup()` with `!closing.IsCancellationRequested`.
  - *Status*: **VERIFIED**

---

### 5. Every place in the code that treats a source that is not a file as a SQL database

1. [Form1.Ai.cs](file:///C:/Projects/Woord/Woord/Form1.Ai.cs#L133) (`DatabasesForChat`): `settings.DataSources.Where(s => !s.IsFile)` — **in plan** (`IsDatabase`).
2. [MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L48-L53) (`LoadAsync`): `_ => QueryAsync(...)` — **in plan** (`XafApi`).
3. [MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L39) (`Named`): `IsFile ? ... : ""` (falls back to kind name) — **in plan** (name after `Entity`).
4. [MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L33) (`IsEmpty`): `string.IsNullOrWhiteSpace(Name + FilePath + ConnectionString + Query)` — **MISSING in plan** (BLOCKING above).
5. [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L256-L265) (`ShowKind`): `(filePanel.Visible, databasePanel.Visible) = (fromFile, !fromFile)` and `_ => @"C:\path\to\file.db"` (plus 6-row `layout` at [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L65-L95) and `SetEnabled` at [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L343)) — **only partially implied** by "gets a third panel" (missing `SetEnabled` is BLOCKING above).
6. [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L203) (`Add`): copies `ConnectionString` — **in plan** (copy address and login).
7. [MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L132-L163) (`Connect`, `TablesAsync`, `Quote`) and [MergeSource.Ask.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.Ask.cs#L27-L44) (`AskAsync`, `ColumnsAsync`): guarded by `Connect`'s `default: throw InvalidOperationException` — **safe as-is**.
8. [Form1.Data.cs](file:///C:/Projects/Woord/Woord/Form1.Data.cs#L27) (`Sources` hint) and [Form1.Data.cs](file:///C:/Projects/Woord/Woord/Form1.Data.cs#L126) (> 63 columns message) — **in plan**.
9. [Form1.MailMerge.cs](file:///C:/Projects/Woord/Woord/Form1.MailMerge.cs#L20) (`Select Data` button hint: `"Choose a CSV file or a database query"`) — **missing in plan** (text only, alongside `Sources` hint).

---

### 6. Assumptions the plan depends on

1. **XPO XAF Web API behaves identically to the measured EF Core MainDemo** (auth token format, OData entity list, date/decimal/enum/reference serialization): **none exists** (only mock server + EF Core MainDemo by hand).
2. **`@odata.nextLink` / `@nextLink` always carries paging state solely in the query string of an absolute URL targeting the same entity path**: **none exists** (plan tests only `next link with another host, the same link twice` on a mock server; no test for path-based paging, relative next links, or real XAF `PageSize` pagination).
3. **Preview `$top` 400 fallback streams without buffering the full response, does not re-login, and preserves user-supplied `$top`**: **none exists** (plan has `$top refused`, which does not prove streaming/no-second-login/user `$top`).
4. **All OData dates match the measured `DateTimeOffset` shape and parse cleanly with year 1 -> empty**: **none exists** for `DateOnly` (`Edm.Date` `"2026-12-31"`), `"0001-01-01T00:00:00+01:00"`, or all-null columns (plan tests only `dates, the year 1, text that looks like a date in one record only`).
5. **Per-value `long`/`decimal`/`double` conversion and `@`-stripping produce valid `DataTable`s for all Woord consumers**: **none exists** for `1e-30` underflow, mixed `long`/`decimal`/`double` columns in `GridView` sort and `ChartNumbers`, multi-level `$expand`, `<Collection>@odata.nextLink`, or `Edm.Binary` -> `ExcelFile.Write`.
6. **OData `Filter` option encoding preserves `&` / `=` / `+` inside single-quoted literals**: **none exists** unless `filter and options encoded` explicitly includes literals like `'R&D'`.
7. **Server 401 bodies are short, plain text, and never echo the password or token**: **none exists** (plan has `wrong password (one try)` and `HTML instead of JSON`, not a secret-echoing or oversized 401).
8. **`DataSourceForm` changes do not delete unnamed XAF sources, leak passwords on kind switch, or leave `xafPanel` editable during `Run`**: **none exists** (plan tests only `switching between sources changes nothing; the list; Add; the note about http`).
9. **Every XAF JWT matches the chosen "looks like a token" check**: proved only for the two mocked forms (`both forms of the token`), not against non-default XAF token configurations.

BLOCKING: 9, SHOULD-FIX: 4, ACCEPTED-RISK: 1
