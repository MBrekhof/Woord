### 1. Round 1 findings (F1–F14)

- **F1**: **FIXED** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L35); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L93-L99) and [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L122-L127) (real `HttpListener` test; exercises `Root` and `POST /hr/api/Authentication/Authenticate` + `GET /hr/api/odata/Employee`).
- **F2**: **FIXED** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L53) and [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L62); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L159-L164) and [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L320-L366) (real tests; exercise both `EntitiesAsync` filtering `url`/`../x` and `ReadAsync` rejecting bad entity names before any HTTP call).
- **F3**: **NOT-FIXED** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L69) and [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L89-L90); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L204-L220) is real, but uses `$filter=x` (no quotes to expose `%27` vs `'`) and does not test an altered path prefix that still ends in `/<entity>` (see section 2).
- **F4**: **NOT-FIXED** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L35), [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L105), and [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L179-L187); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L98) and [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L133-L135) are real, but only test unescaped `Se cret&1` in a 401 `text/plain` body—not the JSON-escaped body `Se cret\u00261` or secrets in `Reason(answer)` (see section 2).
- **F5**: **FIXED** (F5a/F5b; F5c **OBSOLETE**, accepted) — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L64), [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L73-L78), [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L122-L128); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L169-L201) (real HTTP tests; exercise quoted `&`, user `$top`, and single-login 400 retry).
- **F6**: **FIXED** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L268-L271) and [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L294-L296); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L251-L263) (real HTTP test; exercises `1e-30` underflow guard and `{long, decimal, double}` column unification).
- **F7**: **FIXED** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L260-L261); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L240-L245) (real HTTP test; exercises `Tasks@odata.nextLink` -> `"2+"`, though mixing `long` and `string` creates a separate sorting issue in section 4).
- **F8**: **FIXED** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L244-L255) and [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L283); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L238-L248) (real HTTP test; exercises 2-level `$expand` with null ancestors and `ID`/`id` -> `id2` collision).
- **F9**: **FIXED** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L297-L314); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L266-L282) (real HTTP test; exercises `Edm.Date`, `0001-01-01T00:00:00+01:00`, all-null column, and mixed date/text).
- **F10**: **OBSOLETE** — Accepted risk; documented in [README.md](file:///C:/Projects/Woord/README.md#L115) (no test).
- **F11**: **FIXED** — [MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L41); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L330-L331) (real unit test exercising `IsEmpty` on each of the 5 XAF fields and blank XAF; `Save` button itself is not clicked in the UI test).
- **F12**: **FIXED** — [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L287-L288); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L340) and [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L381-L388) (real WinForms UI test; exercises untrimmed password, `Add` copying login only, and switching kind XAF -> CSV clearing password from `Sources`).
- **F13**: **FIXED** — [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L385); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L364) (real UI test checking `Assert.False(address.Enabled)` during in-flight login; `Current == null` after removing last source is not tested).
- **F14**: **FIXED** — [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L22), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L148-L160), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L309-L315); [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L344-L395) is real and exercises `note.Visible`, single login, `user` change clearing items, and no preview double-login, but does not exercise 0 entities, closing while signing in, or switching between two populated XAF sources.

---

### 2. `XafApi`: `Root`, `Send`, `LoginAsync`, and `ReadAsync` paging loop

- **[BLOCKING] Password or token leaks into error messages via JSON-escaped 401 echo and unredacted `Reason(answer)` / redirect `Location`** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L100-L108), [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L147), [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L174-L187)
  - *Input*:
    1. `password = "Se cret&1"` (any password containing `&`, `<`, `>`, `+`, `'`, `"`, `\`, or non-ASCII characters). `LoginAsync` sends `{"userName":"Sam","password":"Se cret\u00261"}` (default `JavaScriptEncoder` escapes `&` as `\u0026`). If an endpoint or proxy echoes that request body in a 401 `text/plain` response, `text.Contains(password, StringComparison.Ordinal)` is `false` and the JSON-escaped password is shown in the error message.
    2. HTTP 500 from `LoginAsync` returning `{"error":{"message":"...Se cret&1..."}}` or HTTP 400/500 from `ReadAsync`/`EntitiesAsync` returning `{"error":{"message":"Invalid header Bearer <token>"}}`: `Refused()` invokes `Reason(answer)`, which never checks for `password` or `token`. Similarly, `Send` line 147 does not check redirect `place` for `password` or `token`.
  - *Fix*: Add a helper `HasSecret(string text)` that checks `password`, `JsonSerializer.Serialize(password).Trim('"')`, and `token` (when non-empty), and suppress server text in `LoginAsync`, `Reason(answer)`, and redirect `place` whenever `HasSecret` matches.
  - *Status*: **VERIFIED**

- **[BLOCKING] `ReadAsync` paging loop doubles records on `%27` vs `'` mismatch (silently when `limit` is reached) and accepts altered paths ending in `/<entity>`** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L69-L92)
  - *Input*:
    1. `filter = "Name eq 'Ann'"`, `limit = 100`. `Options` encodes `'` as `%27`, so `seen` starts with `"?$filter=Name%20eq%20%27Ann%27"`. If page 1 returns 60 records and `@odata.nextLink` points back to page 1 with an unescaped quote (`"https://server/api/odata/Employee?$filter=Name%20eq%20'Ann'"`, which is how ASP.NET Core OData formats links), `Uri.TryCreate` leaves `'` unescaped in `next.Query` (`"?$filter=Name%20eq%20'Ann'"`). `seen.Add(next.Query)` returns `true`, page 1 is fetched again, 40 duplicate records are appended, `records.Count >= limit` triggers, and 100 records (40 doubled) are returned with no error.
    2. `entity = "Employee"` with `"@odata.nextLink": "https://server/api/odata/Page2/Employee?$skip=50"` or `"/api/odata/Department(1)/Employee?$skip=50"`: `next.AbsolutePath.EndsWith("/" + entity, StringComparison.OrdinalIgnoreCase)` is `true`, so Woord discards `/Page2/` or `/Department(1)/` and silently reads `/api/odata/Employee?$skip=50` (wrong path/records) without an error.
  - *Fix*: Require `next.AbsolutePath.EndsWith("/api/odata/" + entity, StringComparison.OrdinalIgnoreCase)` and track `Uri.UnescapeDataString(query)` (normalized) in `seen` so `%27` and `'` (or `%2f` and `%2F`) match as the same query.
  - *Status*: **VERIFIED**

---

### 3. `XafApi.Options` and regular expressions

- **[SHOULD-FIX] `Options` double-wraps filters that have whitespace between `?` and the first `$` option** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L119-L121)
  - *Input*: `filter = "? $filter=City eq 'Delft'"` or `"?\r\n$filter=City eq 'Delft'"`. `LineEnds().Replace(filter, " ").Trim().TrimStart('?')` strips `?` after `.Trim()`, leaving a leading space `" $filter=City eq 'Delft'"`. `Option()` (`\A\$\w+\s*=`) fails, so `Options` sends `?$filter=%20%24filter%3DCity%20eq%20%27Delft%27`.
  - *Fix*: Trim whitespace again after `TrimStart('?')`: `LineEnds().Replace(filter, " ").Trim().TrimStart('?').TrimStart()`.
  - *Status*: **VERIFIED**

- **[SHOULD-FIX] `Offset()` runs a variable-length lookbehind `(?<=T.*)` on unbounded strings in `Date()`** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L311-L314)
  - *Input*: A string column whose first filled value is a large string with many `Z`, `+`, or `-` characters (for example, a 100 KB–10 MB base64 `byte[]` field, or `new string('Z', 100_000)` / `"T" + new string('Z', 100_000)`). `Date(string text)` has no length check before calling `Offset().Replace(text, "")` (`(?<=T.*)(Z|[+-]\d\d:\d\d)\z`). Because `(Z|[+-]\d\d:\d\d)` is variable-length (1–6 chars), a left-to-right scan on `[+-Z]` evaluates `(?<=T.*)` backwards to index 0 at every match candidate (O(N²) time); even with an `EndZ`-bounded scan, a multi-MB string containing `T` and ending in `Z` is scanned and copied before `TryParseExact` rejects it. (The other regexes—`OwnPages`, `Token`, `Name`, `Option`, `Parts`, `LineEnds`, `Blank`—are linear; `Parts` has disjoint branches `'` vs `[^&']` and no trailing constraint to backtrack against.)
  - *Fix*: Guard `Date` with `if (text.Length is < 10 or > 35) return null;` (and/or replace `Offset()` with simple index/span checks when `text.Length > 10 && text[10] == 'T'`).
  - *Status*: **ASSUMPTION** (missing length guard and `(?<=T.*)` lookbehind are verified in source; whether .NET 10's `[GeneratedRegex]` emits an O(N²) `[+-Z]` scan vs an `EndZ`-bounded scan was not executed).

---

### 4. `XafApi.Records`

- **[SHOULD-FIX] `Number` throws an unhandled `FormatException` (not `XafException`) on JSON numbers exceeding `double.MaxValue`** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L268-L271)
  - *Input*: `{"value":[{"N":1e309}]}` (valid JSON). `JsonDocument.Parse` succeeds, `TryGetInt64` and `TryGetDecimal` return `false`, and `value.GetDouble()` throws `FormatException` (`System.Text.Json`'s `TryGetDouble` rejects overflow to `Infinity`), escaping `ReadAsync` as a raw .NET exception instead of an `XafException` or text value.
  - *Fix*: Use `value.TryGetDouble(out var d) ? d : value.GetRawText()` (or `throw Unreadable()`).
  - *Status*: **VERIFIED**

- **[SHOULD-FIX] `Collect` + `Settle` leaves `long` and `string` mixed in one `object` column for paged expanded collections, breaking `GridView` sorting** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L260-L261), [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L291-L296)
  - *Input*: `$expand=Tasks` where row 0 has 2 tasks (`2L`) and row 1 has a paged array with `"Tasks@odata.nextLink"` (`"50+"`), or any heterogeneous column (`[1L, "one"]`), as in [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L245) and [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L259). `Settle` only unifies numeric types (`long`/`decimal`/`double`) and leaves `Int64` and `String` mixed in the `typeof(object)` column; sorting that column compares `Int64` with `String` (`Int64.CompareTo` throws `ArgumentException`).
  - *Fix*: In `Settle`, when `kinds.Count > 1` and not all kinds are numeric, convert all non-null values in the column to `string` (`Convert.ToString(row[column], CultureInfo.InvariantCulture)`).
  - *Status*: **ASSUMPTION** (mixed `[2L, 0L, "2+"]` column is verified; whether DevExpress 26.2.3 `GridView` throws unhandled vs catches `ArgumentException` on header click was not executed).

- **[ACCEPTED-RISK] `Collect` overwrites values if a property name containing a space collides with a flattened nested path** — [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L244-L255), [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L283)
  - *Input*: `{"Department":{"Title":"Sales"},"Department Title":"Override"}` (only possible with OData open types/non-C# property names, not standard C# XAF properties). Both produce `name = "Department Title"` in `columns`, overwriting `"Sales"` in the same column; if the top-level property is `null` and a nested object has the same joined name, `objects.Contains(name)` also drops it.
  - *Fix*: Key `columns` and `objects` with a non-space delimiter (e.g. `'\0'`) while passing the space-joined display name to `MergeSource.AddColumn`.
  - *Status*: **VERIFIED**

---

### 5. `DataSourceForm`

Checked event sequences:
- Typing, switching sources, `Add`, `Remove`, switching kind XAF -> CSV -> XAF, and closing while signing in: `ShowCurrent` guards with `showing = true`, `Choice()` strips XAF fields whenever `Kind != SourceKind.Xaf` and does not trim `password.Text`, `SetEnabled` disables `xafPanel` during `Run` and when `Current == null`, `OnFormClosing` cancels `closing`, and `QueryPopUp` guards `ShowPopup()` with `!IsDisposed && !closing.IsCancellationRequested`. No unexpected sign-in, password leak, cross-source field bleed, or permanently disabled window found in these paths.
- One stale-preview sequence remains:

- **[SHOULD-FIX] Changing `Address`/`UserName`/`Password`, opening the entity list, and re-selecting the same entity leaves the previous server's or user's records in `grid` with blank status** — [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L120), [DataSourceForm.cs](file:///C:/Projects/Woord/Woord/MailMerge/DataSourceForm.cs#L148-L160)
  - *Input*:
    1. Preview `Employee` as `Sam` (or on Server A) -> `grid` shows Sam's `Employee` rows and `status` shows `"2 records"`.
    2. Change `UserName` to `John` (or `Address` to Server B) -> `entities.Properties.Items.Clear()` runs, `entities.EditValue` stays `"Employee"`, `grid.DataSource` is untouched.
    3. Open `entities` dropdown -> `QueryPopUp` signs in as `John` (or Server B), populates `Items`, clears `status` to `""`, and opens the popup.
    4. Select `"Employee"` in the popup -> `EditValue` is unchanged, so `EditValueChanged` does not fire; `grid` continues showing Sam's (or Server A's) `Employee` records under John's/Server B's settings with blank status.
  - *Fix*: Clear `grid.DataSource = null; Tell("");` in the `address`/`userName`/`password` `EditValueChanged` handler (or at the start of `entities.QueryPopUp`).
  - *Status*: **VERIFIED**

---

### 6. Assumptions the change depends on

1. **XPO-backed XAF Web API behaves identically to EF Core MainDemo** (auth token, entity list, dates, decimals, enums, references): **none exists**.
2. **Real XAF Web API pagination (`@odata.nextLink` / `@nextLink`)** always keeps `/api/odata/<Entity>` in the path and puts paging state only in the query string without encoding mismatches against `Options`: **none exists** (`Follows_the_pages_to_the_end` tests only mocked `FakeXaf` links with `$filter=x`).
3. **ASP.NET Core OData on real XAF accepts fully percent-encoded `$expand` values** (`Department%28%24select%3DTitle%29`) emitted by `XafApi.Options`: **none exists** (`The_filter_goes_as_it_was_typed` unescapes `r.Address` in `FakeXaf.Addresses` and does not run ASP.NET Core OData).
4. **Every XAF JWT / auth response matches `\A[\w.~+/=-]+\z`** and returns lowercase `text/plain` or `application/json`: **none exists** beyond the two mocked replies in `Signs_in_once_and_takes_the_token_along` and manual MainDemo checks.
5. **Real XAF `DateOnly` (`Edm.Date`) and `0001-01-01` with positive offset** serialize in the tested formats, and timestamps never exceed 7 fractional digits or carry meaningful time-of-day on `0001-01-01`: **none exists** against a real XAF server (mocked only in `Dates_are_as_the_server_writes_them`).
6. **XAF entity property names never contain spaces** (so space-joined flattening cannot collide with top-level properties): **none exists**.
7. **DevExpress 26.2.3 `GridView` does not crash when sorting a `typeof(object)` column mixing `long` and `string`** (`[2L, 0L, "2+"]`, `[1L, "one"]`): **none exists** (`XafTests` never sorts `grid`).
8. **`.NET 10` `[GeneratedRegex]` avoids O(N²) behavior in `Offset()` (`(?<=T.*)(Z|[+-]\d\d:\d\d)\z`)** on long strings with many `Z`/`+`/`-`: **none exists**.
9. **Closing `DataSourceForm` while signing in, removing the last source (`Current == null`), and a server returning 0 entities** work without popup/disable glitches: **none exists** (`The_window_signs_in_when_the_list_opens` covers none of those three).
10. **Deserialized `MergeSource` string properties (`Address`, `UserName`, `Password`, `Entity`, `Filter`) are never `null`** in `settings.json`: **none exists**.

BLOCKING: 2, SHOULD-FIX: 5, ACCEPTED-RISK: 1
