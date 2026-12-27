# CHART-001, review of the diff, round 1: decisions

- Reviewer: Gemini through agy, `gemini-4-neon-high`, conversation b20f38ff-76cf-4520-9788-bf3536380ce6. 388 s, 285,378 input +
  3,249,176 cached + 39,277 output tokens (31,140 of them thinking); not priced by the tool.
- Counts: BLOCKING 0, SHOULD-FIX 0, ACCEPTED-RISK 1. No earlier rounds.
- "Scratch" is a program outside the repo with the same DevExpress version.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| A1: an encrypted .doc loses its charts | ACCEPTED-RISK | A documented limit of DevExpress, next to .odt; not reproduced | README, Limits |
| Remark: Form1 is not the only place that creates a RichEditControl, the chat panel does too | TAKEN | True; it is made after the constructor of Form1 and never loads a document, so nothing changes | `ChatPanel.cs:21` |

Assumptions without a test, according to the reviewer:

| Assumption | Outcome |
|---|---|
| No editor is created before Form1 | By reading only. A new way to start Woord has to switch the charts on as well |
| PDF export on a worker thread while the window is alive | Not tested; the test exports on a worker thread without a window |
| Floating charts, 3D charts, charts in a header | Measured in scratch: kept, with their data. Treemap and sunburst not tried |
| A chart shows in the real window | Seen: a document with a chart opened in Woord |
| Other file formats | Measured in scratch, saved and loaded twice: docx, docm, dotx, doc, dot, rtf and xml keep the charts; mht makes them pictures; odt loses them |
| Record preview, going back after a macro | Not tested. Both work on the open document or on a docx copy, which keeps charts |

Fixed after the last review: only the line in README about .odt and encrypted .doc files.
