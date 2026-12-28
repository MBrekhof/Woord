# Round 1, plan: decisions

Reviewer: Gemini (agy), conversation `38f7ac82-88aa-4431-a276-8568792d28c1`. 472 s, one run. Input 585,808 tokens (another 3,876,879 cached),
output 58,529. Not priced by the tool.

Result: 3 / 3 / 2 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| F1 Deleting the mark of the old paragraph changes the style of the next one, joins tables, or puts the new text in a cell | TAKEN-DIFFERENTLY | The blocks go in first, in a paragraph of their own, so the old one is never gone while text goes in. Then its mark is deleted only where that is safe, and the style of the next paragraph is put back. At the end of the document or of a cell, before a table, before another list, and when the mark is an insertion of the chat, an empty line stays; there is a test for each | `Replace`, `DeleteMark` |
| F2 With All Markup, removed text is found again | TAKEN | Searching happens as in Simple Markup. Tested in all four modes | `Find` |
| F3 Extra line ends next to removed text | TAKEN | `HasText` asks for text that is still there | `Break`, `Replace` |
| F4 A chart that the user inserted counts as one of the chat | TAKEN | The author is compared | `DocumentTools.Charts.cs`, `Edit` |
| F5 Tracking has to be off again before the update ends, also after an error | TAKEN | | `Change` |
| F6a A paragraph with only removed text counts as filled | TAKEN | | `OwnParagraph`, `InsertText` |
| F6b Line ends around a removed paragraph | REJECTED | `\n\n` replaced by `\nNew\n` leaves the range of the removed text, and the new text goes in there; accepted that is right | |
| F7 A removal by another author gets the name of the chat | ACCEPTED-RISK | One user; the text goes either way | |
| F8 With All Reviewers off, edits of the chat do not show as changes | ACCEPTED-RISK | The user turned that off | |

Found while testing, by neither of us in the plan: DevExpress also tracks formatting that nobody changed. A list item that gets a paragraph after it lost
its bullet when that was rejected, and so does a plain Enter of the user. The tools no longer track formatting.
