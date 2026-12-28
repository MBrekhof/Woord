# Round 2, implementation: decisions

Reviewer: Gemini (agy), conversation `2a1c673c-70a2-4136-9491-ec34ca565f39`. 656 s, one run. Input 463,586 tokens (another 4,224,864 cached),
output 88,876. Not priced by the tool.

Result: 1 / 5 / 1 (blocking / should-fix / accepted risk). Of the findings of round 1 it calls F12 and F15 partly fixed; see F5 and F6 here.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| F1 An exception while the table is being filled leaves the editor without painting | TAKEN in part | `EndUpdate` is in a `finally`. The rest not: no value of the four kinds of source is known to fail there | `DocumentTools.Fill` |
| F2 With settings that cannot be read, the list keeps showing the source that failed | TAKEN | With a test | `Form1.LoadSource` |
| F3 A choice made with the keyboard is handled behind the window of the next button, or while something else is busy | TAKEN | Then the choice goes back. With a test for the open window | `Form1.LoadSource` |
| F4a A new source with only a name is dropped | TAKEN | With a test | `MergeSource.IsEmpty` |
| F4b Sources are changed before the names are checked | TAKEN | The names are checked first | `DataSourceForm.Accept` |
| F4c Add takes over a connection, and that is saved without a query | ACCEPTED-RISK | It is in the list, where the user sees it; dropping it could lose a connection that was typed | |
| F5 The chat stays on while a source is being read | ACCEPTED-RISK | Until the new records are there, the old ones are the right ones; editing is refused meanwhile. The chat stops when they are replaced | |
| F6a In a table of contents or another field of several paragraphs, the table goes at the next update of the field | ACCEPTED-RISK | So does everything else that is typed there, also in Word | |
| F6b After a selected paragraph right before a table, the new table lands in the first cell of that table | TAKEN | A triple click is enough for it. With a test | `DocumentTools.InsertTable` |
| F7 Two windows edit the list at the same time | ACCEPTED-RISK | As in round 1 | |

These fixes (about 40 lines) were read by no reviewer.
