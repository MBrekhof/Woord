# AI-005: chat edits as tracked changes

Approved by Martin on 2026-12-27: a switch that makes the edits of the chat show up as tracked changes, to accept or reject one by one. Without it
everything stays as it is: an edit is one step in Undo.

## Measured (26.2.3)

Fourteen edits of the chat with tracking on: a word, a word in bold, a paragraph, a paragraph that becomes a heading with a list or a table, deleting,
joining two paragraphs, inserting text, a list, a table, a merge field, a chart and a picture, at the end and after a text.

- All of them are tracked. Undo takes them back in one step, and Reject gives the old document, every time.
- Accept gives the same document as without tracking, with one exception: a paragraph that is replaced by a heading or a list leaves an
  empty line. The text goes, but the paragraph mark stays.
- A second edit of the same text works: `FindAll` and `read_document` skip what has been deleted.
- The author of a change is `Options.Annotations.Author`, which is empty in Woord.

## Change

Revised after the review of the plan (docs/reviews/2026-12-28-ai-005); D16 in docs/design.md tells how it was built.

- **AI page, group Assistant:** a button *Track Edits* that stays down. Remembered in the settings (`TrackAiEdits`), off at first.
- **`DocumentTools`** gets a function that tells whether the switch is on. `Change` then turns tracking on for the edit, with *Woord AI* as author, and
  puts both back afterwards. When the user is tracking changes already, only the author is different.
- **`change_chart`** looks at whether changes are tracked, because then the old chart stays, crossed out. It asks the same question as `Change`.
- **The empty line** after Accept: when a whole paragraph is replaced by blocks while tracking, its paragraph mark is deleted as well, unless it is the
  last one of the document or of a cell.

## Choices of Claude

- The switch is about what the chat does with its own tools. The commands in the context menu (proofread, translate and so on) are of DevExpress and
  show their result before they change anything. A macro is code of its own; what it did is one step in Undo.
- *As Table* on the Data page is the user's own action, so the switch does not apply.
- Accept and Reject are on the Review page, which is there already.

## Tests

- With the switch on: every kind of edit is tracked, with the author; Accept gives the document of the same edit without tracking, Reject and Undo give
  the old one; tracking and author are as before, also when the edit fails.
- With the switch off: no revisions, as now. With the switch off and tracking on by the user: the author stays that of the user.
- A second edit of text that has a tracked change; `change_chart`.
- By hand: the button in two skins, and a document with tracked edits, with a scripted model.
