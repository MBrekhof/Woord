REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or appsettings.Local.json, and never open
anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a small change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10. Repo: C:\Projects\Woord, uncommitted. Read: git diff -- README.md docs/macros.md
Woord.Tests/MacroGuideTests.cs Woord.Tests/XafTests.cs. Key files around it: Woord/Macros/Macro.cs (how a macro is compiled and run), Woord/Form1.Macros.cs (how the app calls it).

What it does: the macro guide gets a tenth example, a C# script that asks for a password, signs in to the Web API of an XAF application, reads records and adds a line for each. Also three
rules in the guide. The example is run by a test against a fake server, and was run by hand against the MainDemo of DevExpress (48 employees, an empty password, and a wrong password).

Accepted for now, do not report: a macro has no sandbox; the example follows no pages of an answer (@odata.nextLink) and does not dispose of the HttpClient, to stay short; http instead of https is the choice
of the user.

Not wanted: style, naming, praise. An empty findings list is the right answer when the change is sound; do not pad. Be economical with tool calls, and write findings as soon as you have them.

Answer these:

1. There are no earlier rounds. Does the example work inside the real application, and not only in the test? Think of the input box while a macro runs (Woord swallows keys and the mouse for its own
   windows, see Form1.Macros.cs), the thread after an await, and Undo.
2. Is there an input for which the example sends the password somewhere wrong, shows it, or leaves it in the document or in a message?
3. Are the three new rules in the guide true, for Macro.cs as it is? Is something in the text wrong or misleading for a user who copies the example?
4. Do the two new tests really exercise what they claim, and can one hang or fail at random?
5. Every ASSUMPTION the change depends on: name the test that proves it, or say none exists.

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
