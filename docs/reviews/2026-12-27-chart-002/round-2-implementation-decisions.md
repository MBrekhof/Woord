# Round 2, implementation: decisions

Reviewer: Gemini (agy), `gemini-4-neon-high`, conversation `5fadb5e1-afac-46c6-8baa-4c36f46acd34`. 685 s, one run, 1549 steps. Input 194,138 tokens
(another 1,063,072 cached), output 102,053. Not priced by the tool.

Result: 5 / 2 / 0 (blocking / should-fix / accepted risk). Of round 1: 11 fixed, 3 obsolete, the rest partly; what was left is in the table.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 2.1 Labels become the wrong numbers when a chart becomes a scatter | TAKEN | The labels go through the same reading as a column. When it can go two ways, it is refused. It now happens before the type changes | `Labels_that_can_be_read_two_ways_do_not_become_numbers`; the saved file has `numRef` for X |
| 2.2 Order of the ways to read on a Windows with a decimal comma; sorting looks at one way only | TAKEN | The decimal sign of Windows goes first; sorting uses the same reading of the whole column | `Reads_a_column_one_way` (fr-FR), `Puts_numbers_and_dates_in_order` |
| 3.1 A table without outer pipes puts numbers under the wrong series | TAKEN | The pipes come off only when every line has them on that side | `Reads_a_table_without_all_its_pipes` |
| 3.2 A row of dashes is dropped | TAKEN | Only the second line can be the ruler | `Refuses_a_table_that_is_not_clear` |
| 3.3 `\\` before a pipe | REJECTED | In Markdown tables `\|` is a pipe, whatever stands before it. The number of cells is then wrong, so it is refused and not misread | the check on the number of cells in `FromTable` |
| 4.1 Hidden rows, labels and error bars from cells | TAKEN | All refused, and the values that stay are compared as well | `Charts_laid_out_by_someone_else` (hidden row); no test for error bars and labels from cells |
| 4.2 Legend stays when one series is left | REJECTED | After leaving out 2025 the legend is the only thing that says that the rest is 2026 | `NeedsLegend` in `WordChart.cs` |
| 5.1 A failing insert leaves half a change, or undoes something of the user | TAKEN | The chart is made in a document of its own, as for a change; `Undo` is gone | `Insert` in `DocumentTools.Charts.cs` |
| 5.2 A comment on a chart that is itself a tracked insertion is lost | TAKEN | The copy keeps its comments when the old one goes away for real. `Revisions.Get(range)` misses an insertion that is wider than the chart, so all are compared | `A_comment_on_a_chart_that_is_a_tracked_insertion_stays` |

Assumptions without a test (question 7): 1, 7, 9 and 14 have one now, and there is one with the merged data showing. 6 is gone with `Undo`.
8 stays without: no chart is known that makes DevExpress throw while it is described.

Left as it is (from reading the code, not tried): with Track Changes on, a comment on a chart that another author inserted can
appear twice. Nothing is lost.

## Fixed after the last review

Nobody but Claude has read these: about 100 lines in `ChartNumbers.cs`, `WordChart.cs` and `DocumentTools.Charts.cs`, everything marked TAKEN above.
The largest are `Insert` through a document of its own, and `ReadColumn`. All 345 tests pass, and the three tools were tried in Woord's
own window with a scripted model.
