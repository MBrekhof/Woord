# Round 1, plan: decisions

Reviewer: Gemini (agy), `gemini-4-neon-high`, conversation `536a7c66-dcdf-4705-9e5e-f314051ae370`. 912 s, one run. Input 391,981 tokens
(another 5,429,207 cached), output 86,411. Not priced by the tool.

Result: 7 / 4 / 1 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| F1 `FormClosed` removes the copy although nobody answered | TAKEN-DIFFERENTLY | `MayGo` after an accepted answer; without it the copy stays. The part about Quit after an exception and then No is REJECTED: No is an answer | `Autosave`, both `OnFormClosing` |
| F2 Pause and Resume around a macro | TAKEN | Nothing is removed while paused, the new copy comes before the old one goes, `Resume` in a `finally` | `Autosave`, `Form1.RunMacro` |
| F3 The list of data validation is closed by a copy | OBSOLETE | F4 writes without touching the editors | |
| F4 `SaveDocument` of the workbook calculates, sets a date, shows Saving | TAKEN | The exporters directly. Typing in a cell is no longer a reason to skip | `SheetForm.TakeSnapshot` |
| F5 A damaged or locked Word copy opens as an empty document | TAKEN | The return value, a check that the zip is whole, and the password after loading | `Form1.OpenRecovered` |
| F6 VBA macros are lost | TAKEN | `.docm` when the model has them, also when going back after a macro | `Form1.TakeSnapshot`, `FormatOf` |
| F7 `Unreadable` comes later and wipes what was opened since | TAKEN | Not during a recovery; a copy opens after the last question | `SheetForm.OpenRecovered` |
| F8 A held copy cannot be opened by the other window | TAKEN | Let go of just before that window starts. The short moment in between is accepted | `Autosave.Offer` |
| F9 New in the Excel window raises no `ModifiedChanged` | TAKEN | `EmptyDocumentCreated` and `DocumentLoaded` call `Changed` | `SheetForm` |
| F10 Empty files of someone else are removed | TAKEN | The extension is checked first | `RecoveryCopy.Abandoned` |
| F11 Dragging, a failed copy, opening a PDF during the questions | TAKEN in part | Not while a mouse button is down; a failed copy is tried again. A window that opens a file never opens a copy itself, so there is no race | `Autosave` |
| AR1 Unfinished IME text | ACCEPTED-RISK | As the reviewer says | |
