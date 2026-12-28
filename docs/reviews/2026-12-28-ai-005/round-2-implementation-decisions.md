# Round 2, implementation: decisions

Reviewer: Gemini (agy), conversation `18f1acc2-55ae-450b-9470-98109d6ff021`. 615 s, one run. Input 757,807 tokens (another 7,830,288 cached),
output 74,199. Not priced by the tool.

Result: 4 / 2 / 1 (blocking / should-fix / accepted risk). All seven are real: tests written first failed in 15 cases, and finding 4 also happened
without tracking.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 Removing text across a paragraph end gives the next paragraph another style, also after Reject | TAKEN-DIFFERENTLY | One mechanism for 1 and 3: `Change` notes the style and list of every paragraph that is there after Reject, and puts back what the edit overwrote. Tracking formatting again would bring back the lost bullets | `Old`, `PutBack` |
| 2 A picture, chart or text in a heading or list item of which the text was removed takes its format away | TAKEN | It gets a paragraph of its own. A *blank* heading or list item is still used: after Reject an empty line has another format, and nothing else is lost | `IsFree` |
| 3 A heading of which a part becomes a list or a heading loses its style after Reject | TAKEN-DIFFERENTLY | As 1. With tracking the rest of the heading stays a heading, without it it becomes normal text, as before | `Old`, `PutBack` |
| 4 Two occurrences directly next to each other: one of the two new texts disappears | TAKEN | Numbers instead of live ranges. With tracking an empty line stays between the two | `ReplaceText` |
| 5 Empty lines after a part of a paragraph, more than one paragraph, or at the cursor | TAKEN | The paragraph in which the removed text ends counts; text at the cursor takes the same way | `Replace`, `InsertText` |
| 6 Searching with All Markup on moves the page | TAKEN in part | It happens within one update, so nothing is drawn in between. A horizontal scroll position can still be lost: a search of our own is not worth that | `Find` |
| 7 A tracked change of format by the user can disappear | ACCEPTED-RISK | Contrived; the format itself stays | |

Because of `PutBack` the limit on lists in `DeleteMark` could go: a paragraph in front of a list that becomes a heading no longer leaves an empty line.
