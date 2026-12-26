# XLS-001, diff review round 1 (2026-12-26)

Reviewer: in-session Anthropic subagent, correctness only. 682 s, 241,778 tokens, 6 findings (3 high, 1 medium, 2 low),
the first five reproduced on a copy.

| # | Severity | Finding | Decision |
|---|---|---|---|
| 1 | High | "Yes" on the save question saves, but the window stays open: the control does not call the workbook saved | Taken, test |
| 2 | High | Cancelling the password of an .xls leaves an empty sheet under the name of the file that was open, so Save empties that file | Taken: another file opens in a window of its own |
| 3 | High | After Save As to PDF or CSV the window goes on with that file, and closing drops the changes in the workbook | Taken: such a file is a copy, the workbook keeps its name and stays unsaved, test |
| 4 | Medium | A comment that is still being typed is lost on close | Taken |
| 5 | Low | One wrong password ends in "It is damaged" | Taken: it asks again |
| 6 | Low | The Open dialog of the Word window leaves out Excel templates | Taken |
| - | - | Not reproduced by the reviewer: Save follows a change of the current folder when the file was given as a relative path | Taken: one call to `Path.GetFullPath` |
| - | - | From the reviewer's list of things not checked: a save that fails halfway (full disk) loses the file, because DevExpress empties it first | On card XLS-002 |

## Fixed after the last review

All of the above except the last row; no reviewer has read these fixes. The reviewer's scenarios were run again on the fixed
code. Not tried: a workbook with macros, and AI answers of a real provider.
