# Round 1, plan: decisions

Reviewer: Gemini (agy), `gemini-4-neon-high`, conversation `0fcccdcd-2a34-4c1a-9d7d-ab676c8698fa`. 632 s, one run. Input 196,652 tokens
(another 3,030,755 cached), output 69,974. Not priced by the tool.

Result: 8 / 10 / 1 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| F1 Taking over the old source: half filled in, without a name, a name that is there already | TAKEN | Anything filled in counts; one function gives a name that is not taken | `MergeSource.Named`, `AppSettings.TakeOver` |
| F2 Another window changed the list | TAKEN | The list is read again when it opens and when a source is chosen | `Form1.Data.cs` |
| F3 Two windows edit the list at the same time | ACCEPTED-RISK | The same as for the models and the MCP servers | |
| F4 Going to another source in the window starts a preview, or leaves that of the previous one | TAKEN | | `DataSourceForm.ShowCurrent` |
| F5 The list can be used while a source is being read | TAKEN | Only Cancel stays on | `DataSourceForm.SetEnabled` |
| F6 Cancel while reading can end as OK | TAKEN | | `DataSourceForm.Run` |
| F7 Enter runs a query; names are checked after reading | TAKEN | No default button; names first | `DataSourceForm.Accept` |
| F8 The list in the ribbon shows a source that is not the one loaded | TAKEN | The window remembers which source its records came from; the list shows that one, or nothing when it has been changed since | `Form1.ShowSources` |
| F9 No records | TAKEN | The old records stay | `Form1.LoadSource` |
| F10 Another source marks a saved document as changed | TAKEN | Was there already; also in `RefreshRecord` | `Form1.UseData` |
| F11 Going back to the old choice reads again; the wrong source remembered | TAKEN | | `Form1.ShowSources`, `UseData` |
| F12 The chat goes on while the records change | TAKEN in part | The chat stops when the records are replaced. The name of the source in the answers of the tools is left out: they are the columns of the records that are loaded at that moment | `Form1.UseData` |
| F13 Right after a table, DevExpress makes one table of the two | TAKEN | An empty line in between | `DocumentTools.InsertTable` |
| F14 In a header or text box | TAKEN | | same |
| F15 Inside a field | TAKEN-DIFFERENTLY | The table gets a paragraph of its own after that of the cursor, as a chart does, so never inside a field | same |
| F16 A protected document | TAKEN | As Table can be used when the Table button of the editor can | same |
| F17 Selected text, a list, a heading | TAKEN-DIFFERENTLY | By the paragraph of its own; selected text stays | same |
| F18 Tracked changes: every cell counts as formatted | TAKEN | | same |
| F19 Which cells are numbers, how a date is written | TAKEN | As the charts do it: a column of a CSV counts as numbers when all of it can be read as numbers. Not with a zero in front, as in an article number | same |
