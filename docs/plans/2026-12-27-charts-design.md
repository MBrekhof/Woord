# Charts through the chat (CHART-002): design

Approved by Martin on 2026-12-27. Points marked (Claude) were filled in afterwards and are open for a veto.

## Goal

The user asks the chat for a chart, and it appears in the document as a real Word chart. Typical use: a report on the status as it
is now. After that the chart is finished: nobody refreshes the data.

## What the user does

- "Make a bar chart of the table under Results."
- "Put a pie chart of the number of customers per city after the introduction."
- "Make it a line chart and leave out 2024."

## Decided

- **Real Word chart** (`Document.Shapes.InsertChart` with its worksheet), not a picture. Made and changed through the chat.
- **Numbers from the document:** the model reads a table or the text and passes the numbers on. It can misread, so its answer lists
  the numbers it used.
- **Numbers from CSV or a database:** the data chosen with Mail Merge, Select Data (`records` in `Form1.MailMerge.cs`). The model picks
  the columns and the calculation (sum, count, average or none); Woord calculates from the rows. The rows do not go to the
  provider, only the column names.
- **All rows together.** In a mail merge every letter gets the same chart.
- **No refresh**, by hand or by itself, and no link to the source is kept in the document.
- **Types:** column, bar, line, area, pie, doughnut, scatter.
- **Above about 50 groups** no chart: the chat says so and suggests grouping or a top 10.
- One Undo takes the chart, or a change to it, back.

## Not in this card

A window to edit the data, a chart per letter with the numbers of that recipient, charts from an Excel sheet, refreshing.

## Approaches considered

| Way | Trade-off | Outcome |
|---|---|---|
| Real Word chart, through the chat | Editable in Word; DevExpress has no screens of its own for charts | Chosen |
| The same plus a data window | Correct a number without the chat; one more window to build | Not now |
| Chart as a picture | Full control of the look; the numbers are frozen | Dropped |

## Filled in (Claude)

- What a tool returns to the model never holds values or group names from the CSV or database, also not in an error. So "14 groups", and
  "3 of 200 values in Amount are not numbers", without those values.
- A CSV column is all text. It counts as numbers when every value that is filled in can be read as one, first the way Windows is set, then
  with a decimal point. Otherwise no chart, and the message says which column is the problem.
- Empty values are skipped; "count" counts rows.
- Changing a chart is: type, title, leaving out or keeping groups and series by name, or all new numbers. The user names what to leave
  out; Woord looks it up in the data sheet of the chart.
- The model has to be able to point at an existing chart, so the reading tools show where a chart stands, with its number, title and type.

## Measured (scratch project, 26.2.3)

- Inserting inside `Document.BeginUpdate` is one undo step; redo brings the chart back with its data.
- Changing a value in the worksheet of a chart works, also after saving and loading again. DevExpress ticket T1294393 reports an
  exception there in an older version; not seen in 26.2.3.
- The mail merge copies a chart into every letter, and the PDF shows it.
- Not measured yet: whether changing an existing chart (type, data) can be undone in one step, and what `GetText` gives for a chart.

## Next

An implementation plan, a review of that plan, then the build with tests.
