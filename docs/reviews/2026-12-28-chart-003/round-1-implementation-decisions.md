# Round 1, implementation: decisions

Reviewer: Gemini (agy), conversation `36a8e1bb-e42c-40aa-b3f5-eaaaea9648aa`. 419 s, one run. Input 206,313 tokens (another 2,932,887 cached), output 39,398. Not
priced by the tool.

Result: 1 / 4 / 1 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| F1 A fixed maximum of 0 or less, and then a minimum of 0: DevExpress fails while drawing | TAKEN | The axis stays as it is then | `SetStart` |
| F2 Columns on two axes, and only new numbers | REFUSED | Woord does not make such a chart, and the second axis stays as its maker left it | |
| F3 Values that are in the chart itself and not in the sheet: a start at 0 would be removed | TAKEN | Such a chart is left alone | `SetStart` |
| F4 100% stacked columns get a fixed 0 as well | REFUSED | They start at 0 anyway, so nothing changes on screen | |
| F5 Taking out the only group with a negative value leaves the start as it was | TAKEN | With a test | `LeaveOut` |
| F6 A line that its maker started at 0 gets an automatic start with new numbers | ACCEPTED-RISK | Cannot be told apart from a 0 that Woord set | |

The fixes (four lines) were read by no reviewer. F1 and F3 have no test: Woord cannot make such a chart itself.
