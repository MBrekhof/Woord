# Blind review of f6a15f4 (DATA-003, an XAF application as data source)

I read this from the commit and ran nothing. "VERIFIED" means it follows from the code as written. "ASSUMPTION" means it also depends on behaviour of a server or library that I did not run.

I found no leak of the password or the token, no records under the name of another source, and no login that repeats by itself.

## Findings

### 1. SHOULD-FIX: a time stored with the year 1 becomes empty without a word
- **Where:** `Woord/MailMerge/XafApi.cs:313`, `date.Date == default ? DBNull.Value : date`.
- **Input:** a `DateTime` property that holds only a time, for example `{"Start":"0001-01-01T08:30:00+01:00"}`. The comparison ignores the time, so 08:30 becomes `DBNull`. If the whole field is like that, the column is blank in the preview, the letters and the tables, with no message.
- **Why not BLOCKING:** D20 says "The year 1 is empty", and it only affects applications that keep times this way. The reason in the comment (XAF shows it as empty) holds for `DateTime.MinValue`, not obviously for 08:30 on that day.
- **Test gap:** `Dates_are_as_the_server_writes_them` only has year-1 values at 00:00:00, so it passes with or without this fault.
- **Fix:** `date == default`. Both existing test values stay empty. Add a case with 08:30.
- **Status:** VERIFIED for the loss in Woord. ASSUMPTION that real applications hold such values and show them.

### 2. SHOULD-FIX: an entity with an accent in its name can never be read when the server sends pages
- **Where:** `XafApi.cs:93`, `next.AbsolutePath.EndsWith("/api/odata/" + entity, ...)`.
- **Input:** entity `Patiënt` with a next link `.../api/odata/Pati%C3%ABnt?$skip=100`. `Name()` (`\w+`) allows the name, and the first page is read. `Uri.AbsolutePath` is always escaped (`Pati%C3%ABnt`), so it never ends with the raw name. Every such read stops with "gives Patiënt in parts, in a way that Woord does not know".
- **Effect:** an error, so nothing is silently missing. The user has no general way around it.
- **Fix:** compare with `"/api/odata/" + Uri.EscapeDataString(entity)`. Add one paged test with an accent.
- **Status:** VERIFIED by reading. No test has such a name.

### 3. ACCEPTED-RISK: half an emoji in one record makes the whole entity unreadable, with a technical message
- **Where:** `XafApi.cs:267` (`value.GetString()`), also `:220` (`Text`), which `Reason` uses at `:188`.
- **Input:** a text that was cut in the middle of an emoji, sent as `{"Note":"abc\ud83d"}`. `JsonDocument.Parse` accepts it, but `GetString` throws `InvalidOperationException`. The code only turns `JsonException` into a message.
- **Effect:** the user sees a .NET text about UTF-16 that names no field, and gets no records. In `Reason` the real refusal is lost in the same way. There is no crash, because the window and the ribbon catch every exception.
- **Fix:** catch `InvalidOperationException` around the reading of a record and in `Reason`. Give `Unreadable()`, preferably with the name of the field, so that the user can leave it out with `$select`.
- **Status:** ASSUMPTION (.NET behaviour from knowledge; whether the server writes such a text was not tried).

### 4. ACCEPTED-RISK: two messages do not go through `HasSecret` completely
- **Where:** `XafApi.cs:167-168` (`e.Message` of `HttpRequestException`) and `:153` (only the path of a redirect is checked, not the host).
- **Input:** a broken or hostile server that repeats the password or token in a malformed header line, which .NET quotes in its exception, or in the host name of `Location`.
- **Effect:** the secret appears on the screen of the user who typed it. It is not sent or saved anywhere.
- **Fix:** check `e.Message` and the whole `there` with `HasSecret`, and leave them out when it is true.
- **Status:** ASSUMPTION for the exception text. VERIFIED that neither is checked.

### 5. ACCEPTED-RISK: extremely small numbers lose digits
- **Where:** `XafApi.cs:280`.
- **Input:** `{"N":1.26e-27}`. `TryGetDecimal` rounds to 28 decimals and gives `0.0000000000000000000000000013`, which is not 0, so it is kept. The guard only catches numbers that become exactly 0.
- **Fix:** use the decimal only when it is 0 or not smaller than about 1e-10 in size, otherwise the double.
- **Status:** ASSUMPTION (rounding of `TryGetDecimal`; the comment in the code relies on the same rounding).

### 6. ACCEPTED-RISK: an older Woord drops all settings once a source of this kind is saved
- **Where:** `Woord/MailMerge/MergeSource.cs:13` (new value `Xaf`), with `Woord/AppSettings.cs:62-70`.
- **Input:** save an XAF source, then use a version from before this commit. That happens with an installed copy beside a newer build, or after going back to `Woord.old` as `install.ps1` describes.
- **Effect:** the old version does not know `"Kind": "Xaf"`, and treats the file as damaged. It starts with empty settings, and its next save overwrites the file, including API keys and all other sources. The old file is kept as `settings.json.damaged`, which then also holds the XAF password after the source is removed.
- **Fix:** nothing in this commit can repair the older version. Close old windows before saving such a source. For later kinds, read an unknown value as "skip this source" instead of failing on the whole file.
- **Status:** VERIFIED in the code of this commit. ASSUMPTION that the older version reads the settings in the same way.

## Answers

### 1. `XafApi`: address, login, pages
- **Where requests go:** always `root` plus a fixed path, a `\w+` name and a query. Redirects and cookies are off. User information, query and fragment of the typed address are dropped. Of a next link only the query is used, so nothing goes to another server. A system proxy is still used, as for any Windows program.
- **Login:** one POST per reading. A 400 on `$top` repeats only the GET, once, with the same token.
- **Secrets in messages:** covered, except for finding 4.
- **Records:** a link to another entity, a circle, or a return to the first page is an error. An answer that is cut off is an error too. I found no doubled or missing records without an error, provided the server gives a next link when it limits an answer (see the assumptions).
- **Paging fault:** finding 2.

### 2. `Options` and the regular expressions
- **Speed:** all expressions are linear on their input. In `Parts` the two alternatives start with different characters and nothing follows the group, so there is no backtracking. The lookbehind in `Offset` only runs on texts of at most 35 characters.
- **Other form:** only a line break inside a quoted text changes, into a space. That is not worth a change.
- **As typed, but perhaps not as meant:** a filter copied from a browser in escaped form is taken literally. `$filter=startswith(Name,'R%26D')` searches for `R%26D` and gives 0 records. That fits the README ("as they are").
- **Mistakes:** options without a first `$...=`, or on separate lines without `&`, become part of one filter. The server should refuse that with a message.

### 3. `Records`
- **Columns:** they go by full path, and all columns exist before the row is made, so a value cannot land in another column. Names that differ only in capitals get a number.
- **Null references:** the column of an empty reference is removed only when it holds no value in any record.
- **Lost or changed values:** findings 1 and 5.
- **Exceptions that are not a message for the user:** finding 3.
- **By design:** a list becomes its number, also a list of plain values. A text field in which every value looks like a date becomes a date column.

### 4. `DataSourceForm`

| Order of events | Result |
|---|---|
| Switch to another source | All fields are replaced while `showing` is on. No store, no preview, no login. List and preview are emptied. |
| Type in address, user or password | List and preview are emptied, the chosen entity stays. No login. |
| Open the list | One login. The choices are disabled meanwhile, and enabled again in `finally`. |
| Choose an entity | One preview with one login. The old preview goes first. |
| Close while signing in | Cancelled. The popup is not shown and nothing is written to the closed window. |
| Add | Takes kind, address, user and password along, not entity or filter. |
| Remove | Shows the next source, or empty fields. |
| Another kind and back, same source | The hidden fields still hold the values, so everything returns. |
| Another kind, then another source, then back | Address, login, entity and filter are gone. This is the intended side of not saving a hidden password. |

- I found no order in which fields end up in another source, the window stays disabled, or it signs in without a choice of the user.
- After a change of the filter the old preview stays until Preview is pressed, as with a database query. "Use this data" always reads again.

### 5. The password and the token elsewhere
- **Settings file:** the password is in `settings.json` as plain text, as the README says, and only for a source of this kind. It is also briefly in `settings.json.new`, which is deleted when saving fails, and in `settings.json.damaged` (finding 6).
- **Token:** only in the memory of one `XafApi`, which is disposed after the reading.
- **Chat and its tools:** they get only sources with `IsDatabase`, so no XAF source, not even its name in that list.
- **Macros:** they get the table of records, not the source. A macro can read the settings file, as it could before.
- **Recovery files:** the source is not part of a document. I did not read `RecoveryCopy.cs` line by line.
- **Logs:** I found no logging in the program. `MergeSource` is a record, so its `ToString()` would print the password, but I found no place that does this.

### 6. Assumptions

| Assumption | Test that proves it |
|---|---|
| Login is a POST to `api/Authentication/Authenticate`, and the answer is the token as text or a JSON string | `Signs_in_once_and_takes_the_token_along`, against an imitation. The commit mentions the real MainDemo, by hand. |
| A server that limits an answer always gives a next link | None. If one does not, records are missing without a word, and Woord cannot see it. |
| The query of a next link holds all original options | None. |
| A refused `$top` gives status 400 | `A_preview_asks_for_the_first_records_only`, against an imitation. |
| The time as the server writes it is the one the application shows | None for the application side. `Dates_are_as_the_server_writes_them` only proves that the offset is dropped. Not covered: values in UTC (such as `timestamptz` of PostgreSQL), which the server may convert to its own time zone. |
| XAF shows every value in the year 1 as empty | None (finding 1). |
| A field whose values all look like dates is a date | None. It is a choice in D20. |
| The list opens only after `QueryPopUp`, and emptying it leaves the chosen entity alone | `The_window_signs_in_when_the_list_opens`. |
| Closing the window stops the login | `The_window_can_close_while_it_signs_in`. |
| .NET follows no redirect and sends the token nowhere else | `Goes_nowhere_else`. |
| `GetString` can read every text that `JsonDocument.Parse` accepts | None (finding 3). |
| An escaped path can be compared with the plain name of the entity | None (finding 2). |

BLOCKING: 0, SHOULD-FIX: 2, ACCEPTED-RISK: 4
