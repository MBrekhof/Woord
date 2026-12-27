# Round 1, implementation: decisions

Reviewer: Gemini (agy), `gemini-4-neon-high`, conversation `a118eae4-a6d4-4041-a08d-c4537af49590`. 359 s, one run. Input 441,667 tokens
(another 3,865,407 cached), output 46,418. Not priced by the tool.

Result: 0 / 1 / 1 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 After a macro that calls `SaveDocumentAs` itself and picks PDF, Ctrl+S keeps writing the PDF and never the document | TAKEN | One more condition: with a PDF as current file, Save asks for a name. No test, the dialog of the editor cannot be answered in one | `Form1.Save` |
| 2 A macro that changes a clean document and then opens Save As gets no message about the copy | ACCEPTED-RISK | Nothing is lost: after the macro the document counts as changed, with its star, its recovery copy and the question on closing | |

Of the cases without a test, one got a test: a document with a name, saved as PDF, then Save: that goes to the document. The way through the
real dialog was tried by hand.
