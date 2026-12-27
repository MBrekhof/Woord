# Round 2, implementation: decisions

Reviewer: Gemini (agy), `gemini-4-neon-high`, conversation `404284e1-ea69-4f2b-aff5-d1c7acf416a0`. 536 s, one run. Input 313,647 tokens
(another 3,225,388 cached), output 68,401. Not priced by the tool.

Result: 0 / 4 / 1 (blocking / should-fix / accepted risk). Round 1: 9 fixed, 3 obsolete, 3 not entirely (4, 7 and 12; they return below).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 A link to a file that does not exist gives an error; before, the file was made | ACCEPTED-RISK | Contrived, nothing is lost, and the message names the file | |
| 2 `keep` is cleared before the target is closed | TAKEN | Closing can fail on a share. Cleared only after `CopyInto` has returned | `SafeFile.Write` |
| 3 The list of data validation stays open; the wait cursor is not put back | TAKEN in part | The cursor is put back. `DeactivateDataValidationInplaceEditor` is internal, and an open list holds nothing that is not saved | `Form1.SaveTo`, `SheetForm.Save` |
| 4 `DocumentSaved` comes before the file is there, so the title changes too early | TAKEN | The subscription is gone; `Save` sets the title at the end | `SheetForm` |
| 5 A temporary file that cannot be deleted stays, without a word | ACCEPTED-RISK | As the reviewer says: no clean way, and the message must be about what really went wrong | |

Assumptions without a test that got one: a document and a workbook with a password stay protected; the title of a PDF is the name of the
document. Tried by hand in the real windows, no test: the Save As dialog of both, saving a template, the messages. Not tried: a share, exFAT,
OneDrive, a real full disk, and a `File.Replace` that leaves nothing behind.

## Fixed after the last review

Read by no reviewer: findings 2, 3 (cursor) and 4 above, about ten lines, in the commit of XLS-002. None of them changes something to see, apart
from the cursor.
