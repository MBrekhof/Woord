### Answers

1. **Real app vs. test (input box, thread after `await`, Undo):**
   - **Input box + `InputBlock`:** Works in the real app. `InputBlock.PreFilterMessage` ([Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L190-L195)) only swallows input whose `FromChildHandle(m.HWnd)?.FindForm()` is in `[this, macroWindow]`. `XtraInputBoxForm` is a separate top-level `Form` (`FindForm()` walks `Parent`, not `Owner`), so keyboard/mouse/touch reach the password dialog while `Form1` and `MacroForm` stay blocked. (Minor caveat: omitting `Owner` in `XtraInputBoxArgs` means if the user switches away during the first-run `Macro.Compile` wait, `ShowDialog(null)` has no active owner window.)
   - **Thread after `await`:** Works. `Form1.RunMacro` ([Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L76-L110)), `Macro.Run` ([Macro.cs](file:///C:/Projects/Woord/Woord/Macros/Macro.cs#L96-L112)), and the example's `await` calls omit `ConfigureAwait(false)`, so every continuation resumes on `WindowsFormsSynchronizationContext` (the UI thread) before `Document.AppendText` and `Document.EndUpdate`.
   - **Undo:** Works. `Macro.Run` wraps the entire `await macro(context)` in one `editor.Document.BeginUpdate()` / `locks.Restore(); editor.Document.EndUpdate()` pair while `InputBlock` + `behavior.Drop = Disabled` + `Form1.cs:368` (`macroRunning`) prevent concurrent edits or window close, so all appended lines form a single Undo step, and Cancel / 401 leave the document untouched.
   - **Where the real app still fails where the test passes:** Against an XAF Web API that returns the JWT as a JSON-quoted string (`"eyJ..."`, `application/json`, handled by [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L190-L195) and [XafTests.cs](file:///C:/Projects/Woord/Woord/Woord.Tests/XafTests.cs#L105)), or with a trailing newline, line 262 either sends `Bearer "eyJ..."` (401 on GET) or throws `FormatException` (see finding 3).

2. **Password / secret exposure or misrouting:**
   - **Masking and document safety:** `UseSystemPasswordChar = true` masks input and disables clipboard copy; `InputBlock` + `Application.DoEvents()` drain ([Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L121-L125)) prevents keystrokes from landing in the document; `EnsureSuccessStatusCode()` does not echo request or response bodies.
   - **Three concrete failure inputs:**
     1. **HTTP `307` / `308` redirect** on `POST api/Authentication/Authenticate` sends the JSON body with `password` to the redirect host (finding 1).
     2. **Subpath `address` without trailing `/`** (e.g. `"https://server/hr"`) drops `/hr` and posts `password` to `https://server/api/Authentication/Authenticate` (finding 2).
     3. **Token/body with newline or control chars** causes `new AuthenticationHeaderValue("Bearer", ...)` to throw `FormatException` containing the raw response body (including a Bearer token with trailing newline), which `MacroForm.Report` ([MacroForm.cs](file:///C:/Projects/Woord/Woord/Macros/MacroForm.cs#L156)) displays in the output pane (finding 3).

3. **The three new rules in [docs/macros.md](file:///C:/Projects/Woord/docs/macros.md#L62-L66) and example text:**
   - **Rule 1 (`Write var, not using var`):** Top-level `using var` really does fail with `; expected` in `Macro.cs`, but saying `"outside a method"` is inaccurate (`using var` works inside `{ }` blocks such as `foreach`/`if`), and advising `var` instead of `using (var ...)` misleads users into dropping disposal on streams/files (finding 4).
   - **Rule 2 (`Keep passwords out of a macro`):** True; macros are plain-text `.csx` files, and `#read-records-from-an-xaf-application` matches the heading.
   - **Rule 3 (`PostAsJsonAsync` / `GetFromJsonAsync` need `#r "System.Net.Http.Json"`):** True for `Macro.cs` (`Options` at [Macro.cs](file:///C:/Projects/Woord/Woord/Macros/Macro.cs#L48-L55) omits `System.Net.Http.Json`; `Macro.Refusal` at [Macro.cs](file:///C:/Projects/Woord/Woord/Macros/Macro.cs#L88) blocks `#r` and is only called by [MacroTool.cs](file:///C:/Projects/Woord/Woord/Macros/MacroTool.cs#L25), not by `Form1.RunMacro`). Note that only compile-time `Macro.Check` is tested, not `Macro.Compile` + `Macro.Run`.
   - **Example text:** UI labels (`Data` page, `Sources`, `XAF application`) match [Form1.Data.cs](file:///C:/Projects/Woord/Woord/Form1.Data.cs#L11-L33) and [MergeSource.cs](file:///C:/Projects/Woord/Woord/MailMerge/MergeSource.cs#L19). The real pitfalls for users copying the example are findings 1–3.

4. **Do the two new tests exercise what they claim, and can one hang or fail at random?**
   - **`An_example_that_reads_from_an_XAF_application_does` ([MacroGuideTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroGuideTests.cs#L129-L155)):**
     - **Missing verification:** Does **not** verify that `Authorization: Bearer <token>` is sent on the OData `GET` (finding 6). Also runs via `MacroTests.Run` on a bare `Form`, not through `Form1.RunMacro` / `InputBlock`, and does not test empty password `""` or JSON-quoted tokens.
     - **Can fail at random or hang forever:** `Answer` ([MacroGuideTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroGuideTests.cs#L113-L125)) enumerates process-global `Application.OpenForms` on a `Timer` while other WinForms test classes run in parallel, with no lock, no thread filter, no exception handling, and no timeout (finding 5). `FakeXaf` also has an ephemeral port TOCTOU race across parallel tests (finding 7).
   - **`The_rules_about_the_compiler_hold` ([MacroGuideTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroGuideTests.cs#L158-L165)):**
     - Exercises `Macro.Check` (compiler diagnostics) accurately for top-level `using var` and `#r "System.Net.Http.Json"`, cannot hang or flake, but never calls `Macro.Compile` or `Macro.Run` so runtime loading of `#r "System.Net.Http.Json"` is untested.

5. **Assumptions the change depends on:**
   - `XtraInputBox` receives input while `Form1.RunMacro`'s `InputBlock` is active — **none exists** (only `MacroTests.Run` without `Form1`/`InputBlock` is tested).
   - `await` continuations in a macro resume on the WinForms UI thread — proved by `MacroGuideTests.An_example_that_reads_from_an_XAF_application_does` and `MacroTests.Everything_a_macro_does_is_one_undo_step` (under `MacroTests.With`, not `Form1.RunMacro`).
   - All lines appended after `await` undo in one step — proved by `MacroGuideTests.An_example_that_reads_from_an_XAF_application_does` ([MacroGuideTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroGuideTests.cs#L153-L154); does not assert `!editor.CanUndo`).
   - Password prompt masks input, Cancel sends no requests, 401 stops at `EnsureSuccessStatusCode` without editing the document — proved by `MacroGuideTests.An_example_that_reads_from_an_XAF_application_does`.
   - Empty password (`""`) returns `""` (not `null`) from `XtraInputBox.Show` with `DefaultResponse = ""` and proceeds to authenticate — **none exists** (manual test only).
   - The script sends `Authorization: Bearer <token>` on the OData `GET` — **none exists** (`FakeXaf` ignores `Authorization` and the test only checks `server.Addresses`).
   - The XAF server returns an unquoted, single-line `text/plain` JWT — **none exists** for JSON-quoted or whitespace-padded tokens in the macro example.
   - The server does not `307`/`308`/`302`-redirect `/api/Authentication/Authenticate`, and the user keeps a trailing `/` on `address` — **none exists** for the macro example.
   - Returned JSON records always contain both `"FullName"` and `"Email"` keys (not omitted by XAF member security) — `MacroGuideTests.An_example_that_reads_from_an_XAF_application_does` covers `"Email": null`; **none exists** for omitted properties.
   - Example passes `Macro.Check` and `Macro.Refusal` — proved by `MacroGuideTests.The_examples_work` ([MacroGuideTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroGuideTests.cs#L73-L86)).
   - Top-level `using var` fails with `; expected` — proved by `MacroGuideTests.The_rules_about_the_compiler_hold` ([MacroGuideTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroGuideTests.cs#L161)).
   - Rule 1's implication that `using var` fails anywhere outside a method and `var` is the replacement — **none exists**.
   - `#r "System.Net.Http.Json"` passes `Macro.Check` — proved by `MacroGuideTests.The_rules_about_the_compiler_hold` ([MacroGuideTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroGuideTests.cs#L162-L164)); that it also loads and runs under `Macro.Compile` + `Macro.Run` — **none exists**.
   - Chat tool refuses `#r` — proved by `MacroTests.Refuses_what_the_user_cannot_judge` ([MacroTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroTests.cs#L186-L192)) and `MacroFolderTests.The_chat_can_only_propose_a_macro` ([MacroTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroTests.cs#L232)).

---

### Findings

1. **SHOULD-FIX** — [docs/macros.md](file:///C:/Projects/Woord/docs/macros.md#L258-L260) — **VERIFIED**
   - **Input:** `address` (or a reverse proxy / misconfigured endpoint) answers `POST api/Authentication/Authenticate` with HTTP `307 Temporary Redirect` or `308 Permanent Redirect` pointing to another host (`https://other.example/...`, or `http -> http` / `http -> https`); or `302` to a `200 OK` HTML login page.
   - **Effect:** Default `HttpClient` has `AllowAutoRedirect = true`, so .NET automatically re-sends the `POST` body containing `{"userName":...,"password":...}` to the redirect target on 307/308 (unlike [XafApi.cs](file:///C:/Projects/Woord/Woord/MailMerge/XafApi.cs#L24), which explicitly sets `AllowAutoRedirect = false`), and follows 302 to a 200 HTML page past `EnsureSuccessStatusCode()`.
   - **Fix:** Create the client with redirects disabled:
     ```csharp
     var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(address.TrimEnd('/') + "/") };
     ```

2. **SHOULD-FIX** — [docs/macros.md](file:///C:/Projects/Woord/docs/macros.md#L250) and [docs/macros.md](file:///C:/Projects/Woord/docs/macros.md#L258-L259) — **VERIFIED**
   - **Input:** User copies a subpath URL without a trailing slash, e.g. `var address = "https://server/hr";`.
   - **Effect:** `new Uri(new Uri("https://server/hr"), "api/Authentication/Authenticate")` drops `/hr` and sends `{ userName, password }` to `https://server/api/Authentication/Authenticate` (the wrong application on that host).
   - **Fix:** Enforce the trailing slash in code (`BaseAddress = new Uri(address.TrimEnd('/') + "/")`) instead of relying on the comment.

3. **SHOULD-FIX** — [docs/macros.md](file:///C:/Projects/Woord/docs/macros.md#L262) — **VERIFIED**
   - **Input:** (a) XAF Web API returning the JWT as a JSON string `"eyJhbGci..."` (`application/json`, tested for `XafApi` in [XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L105)); or (b) a login response containing a trailing `\r\n` or multi-line body.
   - **Effect:** For (a), `Authorization: Bearer "eyJ..."` includes literal quotes and the OData GET fails with `401`. For (b), `new AuthenticationHeaderValue("Bearer", ...)` throws `FormatException: The format of value '<body/token>' is invalid.`, and `MacroForm.Report` ([MacroForm.cs](file:///C:/Projects/Woord/Woord/Macros/MacroForm.cs#L156)) displays the raw token/body in the macro output box.
   - **Fix:** Strip quotes and whitespace first, and guard against whitespace before building the header:
     ```csharp
     var token = (await login.Content.ReadAsStringAsync()).Trim().Trim('"');
     if (token.Length == 0 || token.Any(char.IsWhiteSpace)) throw new InvalidOperationException("The server did not return a login token.");
     http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
     ```

4. **SHOULD-FIX** — [docs/macros.md](file:///C:/Projects/Woord/docs/macros.md#L62) — **ASSUMPTION** (top-level `using var` failure is verified by [MacroGuideTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroGuideTests.cs#L161); `using (var ...)` and block-scoped `using var` behavior in `Macro.cs` is standard Roslyn C# Script grammar, not exercised by a test)
   - **Input:** User writes `using var w = new StreamWriter(path); w.Write("...");`, hits `; expected`, and follows "**Write `var`, not `using var`**" literally by changing it to `var w = new StreamWriter(path);`.
   - **Effect:** `w` is never flushed or closed (file stays empty/locked until GC). Also, `"outside a method"` is inaccurate because `using var` works inside any `{ }` block (e.g. `foreach`/`if`) outside a method; only top-level `using var` fails.
   - **Fix:** Reword the rule to state that `using var` does not work at the top level (outside `{ }`), and recommend `using (var ...)` (a `using` block) for anything that needs to be closed/disposed, or `var` when disposal is not needed.

5. **SHOULD-FIX** — [Woord.Tests/MacroGuideTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroGuideTests.cs#L113-L125) — **VERIFIED**
   - **Input:** Running the full test suite where `MacroGuideTests` (no `[Collection]`) executes concurrently with `XafTests`, `MacroTests`, `DocumentToolsTests`, `ImageToolsTests`, or `AutosaveTests` opening/closing forms on other STA threads; or a regression where `XtraInputBoxForm` is not shown / has != 1 `TextEdit`.
   - **Effect:** `Application.OpenForms` is process-global and unsynchronized during `OfType<XtraInputBoxForm>()` enumeration; another thread adding/removing any `Form` throws `InvalidOperationException: Collection was modified` inside `timer.Tick` (bypassing `MacroTests.With`'s `try/catch`). An unhandled `WM_TIMER` exception, a cross-thread `FirstOrDefault()` match, or an unmatched dialog leaves `XtraInputBox.Show` blocked forever (test hangs indefinitely); a compile failure in `MacroTests.Run` also leaks the running timer.
   - **Fix:** Snapshot `Application.OpenForms` under `lock (((System.Collections.ICollection)Application.OpenForms).SyncRoot)` filtering to `!box.InvokeRequired`, wrap the tick handler in `try/catch`, enforce a tick timeout that cancels the box and records failure, and dispose the timer in `finally` (or serialize WinForms dialog tests in a `[Collection]`).

6. **SHOULD-FIX** — [Woord.Tests/MacroGuideTests.cs](file:///C:/Projects/Woord/Woord.Tests/MacroGuideTests.cs#L148-L152) and [Woord.Tests/XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L53) — **VERIFIED**
   - **Input:** Remove line 262 (`http.DefaultRequestHeaders.Authorization = ...`) or send a wrong/quoted token in the example.
   - **Effect:** `FakeXaf.Handle` ignores `Authorization` on `GET`, and `An_example_that_reads_from_an_XAF_application_does` only asserts `server.Addresses`, so the test still passes even when the OData request is completely unauthenticated.
   - **Fix:** Assert `server.Requests` contains `("GET", "/api/odata/Employee?$select=FullName,Email&$orderby=FullName", "Bearer " + XafTests.Token, "")` (or reject unauthenticated GETs in `FakeXaf`).

7. **ACCEPTED-RISK** — [Woord.Tests/XafTests.cs](file:///C:/Projects/Woord/Woord.Tests/XafTests.cs#L32-L37) — **VERIFIED**
   - **Input:** Parallel `FakeXaf` construction in `XafTests` and `MacroGuideTests` (or another local process) grabs the ephemeral port between `free.Stop()` and `listener.Start()`.
   - **Effect:** `HttpListener.Start()` throws `HttpListenerException` at random (pre-existing in `XafTests`, slightly more likely now that `FakeXaf` is shared across two parallel test classes).
   - **Fix:** Retry port allocation a few times on `HttpListenerException` in `FakeXaf`'s constructor.

BLOCKING: 0, SHOULD-FIX: 6, ACCEPTED-RISK: 1
