# Round 3, the fixes of round 2: decisions

Reviewer: Gemini (agy), conversation `84191cfc-4067-4140-b815-7e7e98330dbe`. 700 s, one run. Input 185,319 tokens (another 3,083,613 cached), output
83,859. Not priced by the tool.

Result: 6 / 1 / 0 (blocking / should-fix / accepted risk). For all seven a test was written first, and all but the first input of finding 1 failed.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 A new table counts as text that was there, so nothing or the wrong thing is put back | TAKEN in part | Tracked rows and cells count as new. No matching by identity: with these kinds included the two lists are the same paragraphs | `Old` |
| 2 New text in a blank line loses its format when it is replaced | TAKEN | Blank is: nothing but new text in front of the end of the paragraph | `Old` |
| 3 A heading or list item that the user inserted with tracking loses its format | TAKEN | Only what the author of this edit inserted counts as new | `Old` |
| 4 Blocks for a link: an error at the start of a document, also without tracking; otherwise the new text is lost on Accept | TAKEN | Positions that move along instead of counting from the end; and the new text goes in front of a link or field that was removed | `Replace`, `Outside` |
| 5 Blocks for a table with the text after it are lost on Accept | TAKEN | Removed rows count as removed text, and the new text goes behind them | `Deleted`, `Outside` |
| 6 Without tracking, removed text that is in the document already takes the format of the next paragraph with it | TAKEN | The paragraph end only goes when tracking is on | `Replace` |
| 7 A picture in a removed line changes its line spacing | TAKEN | It gets a paragraph of its own | `OwnParagraph` |

## No fourth round, but random edits

Two rounds in a row brought cases of one kind: text, format or a place that DevExpress moves along with an edit. So after this a throwaway test made random
edits instead: two after each other, in a document with a heading, a blank line, a link, a table and a list, each time followed by Reject, by Accept, and
without tracking.

- 156 runs found one more fault: a blank line after a heading became a heading after Reject. Fixed, with a test.
- After that Reject gave exactly the old document in all 315 runs.
- Accept differs from an edit without tracking in empty lines (at the end of a cell or of the document, known) and where text is replaced across cells of a
  table, where DevExpress joins cells in another way. No text was lost.
