# Round 2, implementation: decisions

Reviewer: Gemini (agy), conversation `307e04a4-a100-4de3-ac68-4302e1209de4`. 802 s, one run. Input 500,022 tokens (another 7,813,453 cached),
output 106,500. Not priced by the tool.

Result: 2 / 2 / 3 (blocking / should-fix / accepted risk). F1 to F10 of round 1 are fixed.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| R2-1 Cancel or closing at the last moment still replaces the file, opens a window, or leaves it half written | TAKEN, one part differently | Cancel counts until the file is replaced. Closing the window is not refused: the program ends after the write has stopped. That goes for the mail merge to one file as well, which had the same fault | `ExcelFile.Write`, `Form1.Write`, `Form1.OnFormClosed` |
| R2-2 A number in a column with times becomes a date | TAKEN | The format goes to the column only when it has nothing but times, otherwise to the cells | `ExcelFile.Write` |
| R2-3 One formula that fills more cells, saved without results | TAKEN | The range is asked for again after calculating. Not tested | `ExcelFile.Read` |
| R2-4 French phone numbers | TAKEN in part | `0# ## ## ## ##`, and with the points in quotes. With bare points DevExpress itself shows `612345678,,,,`, so that one stays a number | `Code` |
| R2-5 Calculating also renews TODAY() and RAND() | ACCEPTED-RISK | Only when a formula has no result, and Excel does the same when it opens the file | |
| R2-6 Durations in the Albanian time format | ACCEPTED-RISK | | |
| R2-7 A decimal close to the largest one gives an error | TAKEN | One condition | `ExcelFile.Write` |

Of the assumptions without a test, these have one now: merged cells that do not start in the corner, a password on an .xls, a mixed column, infinity,
cancelling while the file is written.

Found by hand, not by a test or the review: the boxes for a database also showed with an Excel file, and dates in the new workbook showed as `####` because
the columns were too narrow. Both fixed, both with a test.
