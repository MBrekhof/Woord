# Round 1, implementation: decisions

Reviewer: Gemini (agy, `gemini-4-neon-high`), conversation `2ea335a6-a041-47d4-93b8-244babf62182`. 356 s, one run. Input 86,507 tokens (another 757,731 cached),
output 44,509. Not priced by the tool.

Result: 0 / 6 / 1 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 A redirect (307, 308) takes the password to another server | TAKEN | `HttpClient` follows redirects by default; `XafApi` does not either | the example; the test sends a 307 and counts the requests |
| 2 An address with a path and without a slash at the end loses the path | TAKEN | The example adds the slash itself; the comment about it is gone | the example; the test uses `.../hr` |
| 3 A token in quotes (JSON), or with a line end, does not work or ends up in the message | REJECTED | The example sends no `Accept`, and then XAF gives the token as plain text: seen with the MainDemo of 26.2.3. `XafApi` asks for JSON and so has to know both | |
| 4 "Write `var`, not `using var`" leaves files open, and between braces `using var` does work | TAKEN | Both forms checked with the compiler of the macros | the rule; `The_rules_about_the_compiler_hold` |
| 5 The list of open windows is of the whole process, and tests run next to each other | TAKEN-DIFFERENTLY | The next tick tries again when the list changes meanwhile, and the box always gets an answer, so nothing hangs. No lock: that of the list is not public | `Answer` |
| 6 The test does not see whether the token goes along | TAKEN | | the test compares the whole request |
| 7 Another process can take the free port of the fake server | ACCEPTED-RISK | Was so already, and never seen | |

Of the assumptions without a test, an empty password and running a macro with `#r` now have one. That the input box gets its keys while Woord blocks its own windows follows from
`InputBlock` in `Form1.Macros.cs`; no test runs it.

## Fixed after the last review

Read by no reviewer: the changes of 1, 2, 4, 5 and 6, about 40 lines, nearly all of them tests. The example as it is now was run against the MainDemo again: 48 employees, and a
wrong password stops at the login.
