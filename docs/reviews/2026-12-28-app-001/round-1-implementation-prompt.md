REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

Woord is a DevExpress 26.2.3 WinForms word processor and spreadsheet on .NET 10, Windows only, single user. Every window is a process of its own. Repo:
C:\Projects\Woord, uncommitted. Review the change APP-001 only: git diff -- Woord/Program.cs Woord/Woord.csproj. Other uncommitted files belong to
another change.

What it does: the program and its windows get an icon, and a splash screen shows while Woord starts, only when no other Woord is open (decided by the
user). Measured: the splash screen shows after about 0.7 s, the window after about 2.9 s, and it ends up in front.

Answer these, with DevExpress source where needed (C:\Program Files\DevExpress 26.2\Components\Sources\Win):

1. Can the splash screen stay open, or in front of a question or an error message? Think of an exception in a constructor or in Load, a file that
   cannot be opened, the question about recovered documents, a window that starts minimized.
2. Does the window still get the focus when it was started by a double click on a document, and by another Woord window?
3. IsOnlyWindow: two started at the same moment, other users on the same computer, a Woord that is shutting down. What is the worst that happens?
4. Does the splash screen thread keep the process alive, or change skin, DPI or culture of the main thread?

Scope: only what a user would notice. No style, naming, tests, praise or wishes. An empty list of findings is the right answer when the change is
sound. Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; file and line; the concrete situation that goes wrong; a fix; VERIFIED or ASSUMPTION. Be
economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
