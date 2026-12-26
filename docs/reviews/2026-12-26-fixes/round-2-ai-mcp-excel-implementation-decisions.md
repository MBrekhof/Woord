# Round 2, AI + MCP + Excel as built: decisions

- **Reviewer:** Gemini through `agy`, model `gemini-4-neon-xhigh`, conversation `5af2d6b0-b236-49bf-bffc-ce73d12248fc`
- **Time:** 996 s. **Tokens:** 187,523 input, 649,835 cache read, 141,078 output (328,601 in all). Not priced by the tool.
- **Counts:** 6/5/1 (blocking / should-fix / accepted risk). Reviewed commit: `5aa5dc9`.
- **Result:** 8 taken, 3 rejected, 1 accepted risk.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| F1 servers started after closing, or twice | TAKEN | Both reproduced: a second server started after the window had closed, and two questions at once gave two processes | `Closing_while_connecting_starts_no_other_server`, `Two_questions_at_once_start_a_server_once` |
| F2 "Allow until Woord closes" outlives a changed tool | TAKEN | Reproduced with a server that drops its read-only mark after a restart. Two servers that give a tool the same full name: contrived, left | `Approval_for_the_session_ends_when_the_tool_is_no_longer_read_only` |
| F3 dialogs do not scale | TAKEN | The base size was not set. Looked at all five dialogs at 100% and at a simulated 200%, in a light and a dark skin | `AutoScaleDimensions` in the five dialogs |
| F4 replacing a whole link puts line ends in the wrong place | TAKEN | Reproduced: a heading came out as "Hea" and "d" | `A_heading_in_place_of_a_link_at_the_end`, `A_line_end_in_place_of_a_link` |
| F5 comment being typed is lost on File > New | REJECTED | Done in the real window: DevExpress disables New and Open while a comment or cell is being edited (`IsAnyInplaceEditorActive`), and closing asks to save | run by hand |
| F6 windows overwrite each other's settings | TAKEN | 40 changes at once now all survive. A file that is locked is never replaced by empty settings, and damaged settings are reported in the status bar | `Windows_that_save_settings_at_the_same_time_keep_each_others`, `Settings_that_cannot_be_read_are_not_replaced` |
| F7 finding only a line end does nothing | TAKEN | Reproduced. For other text the paragraph end still stays, and the answer to the model now says so | `Line_ends_as_the_text_to_find` |
| F8 chat goes on behind the save question | TAKEN | Read in the code; the chat now stops when the window closes or another file opens, and a waiting call checks for Stop | `Form1.OnFormClosing`, `Form1.OpenFile`; no test |
| F9 an error while stopping a server, a Test that still runs | TAKEN | Both are now stopped with the rest. A server that is switched off runs on until the next question: accepted | `McpConnections.TryAsync`, `McpConnection.StopAsync`; no test |
| F10 untitled workbook stays open after Yes | REJECTED | Done in the real window: it saved and closed | run by hand |
| F11 text deleted with tracked changes is still found | REJECTED | The test passed on the old code | `Text_that_was_deleted_with_tracked_changes_is_not_found` |
| F12 `%VAR%` and `\"` in a command | ACCEPTED-RISK | Works as at the command prompt | |

## Fixed after the last review

Everything marked TAKEN is unreviewed code. Largest: `McpConnections.cs` and `AppSettings.cs`.

What Martin can see: a message in the status bar when the settings were damaged; dialogs at the right size on a screen above 100%;
the chat stops when another document is opened.
