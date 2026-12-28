# Round 1, implementation: decisions

Reviewer: Gemini (agy), conversation `b60eba59-259c-4af8-80b1-f57f47aa7629`. 468 s, one run. Input 158,675 tokens (another 2,198,493 cached), output
53,068. Not priced by the tool. There was no review of a plan: the card says what it has to be, and the change is about thirty lines.

Result: 0 / 2 / 2 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 An error while the window loads leaves the splash screen open | TAKEN in part | `Application.Run` is within the `try` now. Not for an error while the handle is made, which Windows Forms shows in a window of its own: contrived, and that window is in front | `Program.cs` |
| 2 A shortcut with *Run: Minimized* or *Maximized* works on the splash screen instead of the window (an assumption of the reviewer) | REJECTED | Measured with `Start-Process -WindowStyle`: the splash screen is normal, and the window comes up minimized or maximized | |
| 3 No splash screen when another user has Woord open, or one is just closing | ACCEPTED-RISK | Only the splash screen is missing | |
| 4 Another scale on a second screen could be used | ACCEPTED-RISK | An assumption, not tried: there is no second screen with another scale here | |

While measuring, one start took more than 10 s before the window came, with three reviews running and the files just copied. Four starts after it took 2.5 to 7 s.
