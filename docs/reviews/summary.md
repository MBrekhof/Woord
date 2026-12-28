# Reviews

| Card | Rounds | Findings (B/S/A) | Taken / rejected | Time and tokens | Blind round | Most valuable catch |
|---|---|---|---|---|---|---|
| Design (2026-12-26) | 1 plan | 5/6/1 | 12 / 0 | not recorded | no | Text in form XObjects would have been skipped, so whole parts of a PDF would vanish |
| PDF-001 | 1 diff | 11, not graded | 11 / 0 | 806 s, 235,385 tokens | no | Two tables in a row crash the conversion or end up in each other |
| MAIL-001 | 1 diff | 2/6/5 (high/medium/low) | 13 / 0, parts of 3 carded | 616 s, 202,008 tokens | no | A merge to one file printed the first record's header and footer on every letter |
| AI-001 | 1 diff | 5/7/6 (high/medium/low) | 18 / 0, 3 carded | 1085 s, 332,814 tokens | no | With merge data chosen, an AI edit deleted the wrong characters |
| MCP-001 | 1 diff | 1/4/6 (high/medium/low) | 11 / 0 | 431 s, 168,122 tokens | no | A server could hide in the approval dialog what a call sends |
| XLS-001 | 1 diff | 3/1/2 (high/medium/low) | 6 / 0 | 682 s, 241,778 tokens | no | Answering Yes to the save question saved the file but never closed the window |
| REV-001: AI, MCP, Excel as built | 1 implementation | 6/5/1 | 8 / 3, 1 accepted risk | 996 s, 328,601 tokens | no | After closing the window, Woord could still start an MCP server that nobody stops |
| REV-001: PDF, mail merge as built | 1 implementation | 8/7/1 | 12 / 2, 2 accepted risk | 1180 s, 403,042 tokens | no | Signatures on a scanned letter disappeared without a word |
| REV-002: the fixes in c18c39f | 1 implementation | 6/5/0 | 11 / 0 | 1325 s, 986,850 tokens | no | A second window could wipe the API keys that the first one had saved |
| MACRO-001 | 1 plan, 2 implementation | 7/5/3, 4/3/1, 2/3/1 | 26 / 0 and half of one, 3 accepted risk and half of one | 1358 s, 652,355 tokens without cached input, plus a run that was stopped | no | Checking a macro of the chat already ran part of it (a module initializer), before anyone had read it |
| CHART-001 | 1 implementation | 0/0/1 | 0 / 0, 1 accepted risk | 388 s, 324,655 tokens without cached input | no | Named the cases without a test (other file formats, charts in a header); all turned out fine except the documented limits |
| CHART-002 | 1 plan, 1 implementation | 12/3/1, 5/2/0 | 20 / 2, one carded (AI-004), 2 accepted risk | 1402 s, 596,987 tokens without cached input | no | A table without outer pipes would have put the numbers under the wrong year, without a word |
| IMG-001 | 1 plan, 1 implementation | 3/7/0, 2/3/0 | 15 / 0, parts of 2 not | 1135 s, 597,703 tokens without cached input | no | Inserting a picture would have replaced the theme of the document, and Undo would not have brought it back |
| XLS-002 | 1 plan, 1 implementation | 5/9/1, 0/4/1 | 15 / 1, 4 accepted risk (one of the taken in part) | 1193 s, 752,772 tokens without cached input | no | The temporary name would have ended up inside the workbook: in page headers, in `CELL("filename")` and in links to other files |
| APP-002 | 1 plan, 1 implementation | 7/4/1, 4/1/0 | 15 / 1, 1 accepted risk (three of the taken in part) | 1674 s, 1,173,637 tokens without cached input | no | The copy of unsaved work would have been deleted when Windows shuts down before the user has answered |
| PDF-003 | 1 implementation | 0/1/1 | 1 / 0, 1 accepted risk | 359 s, 488,085 tokens without cached input | no | After a macro that saves as PDF by itself, Save would have kept writing the PDF and never the document |
| DATA-001 | 1 plan, 1 implementation | 8/10/1, 1/5/1 | 20 / 0, 5 accepted risk (three of the taken in part) | 1288 s, 660,238 tokens without cached input | no | Choosing another source would have marked a saved document as changed, and a table after a selected paragraph landed inside the next table |
| AI-005 | 1 plan, 1 implementation, 1 fixes | 3/3/2, 4/2/1, 6/1/0 | 19 / 0, 3 accepted risk (four of the taken in part) | 1787 s, 1,745,521 tokens without cached input | no | Reject would have left headings and list items without their format; and replacing a link at the start of a document would have failed, also without tracking |
| APP-001 | 1 implementation | 0/2/2 | 1 / 1, 2 accepted risk (the taken one in part) | 468 s, 211,743 tokens without cached input | no | An error while the window loads would have left the splash screen open |
| XLS-003 | 1 plan, 1 implementation | 5/5/1, 2/2/3 | 15 / 0, 3 accepted risk (three of the taken in part, one differently) | 1616 s, 763,486 tokens without cached input | no | Formulas saved by other programs would have been read as empty; and a number under a time would have become a date in the new workbook |
| IMG-002 | 1 plan, 1 implementation | 5/5/1, 3/3/0 | 15 / 1, 1 accepted risk (four of the taken in part, two differently) | 1212 s, 581,662 tokens without cached input | no | A link inside the document would have got the address of the licence; and long addresses of photos would have been cut off |
| DATA-002 | 1 plan, 1 implementation | 6/6/2, 0/3/0 | 15 / 0, 2 accepted risk (three of the taken in part) | 1067 s, 431,701 tokens without cached input | no | A query of the chat could have written a copy of a SQLite database, although the file was opened for reading only |
| CHART-003 | 1 implementation | 1/4/1 | 3 / 2, 1 accepted risk | 419 s, 245,711 tokens without cached input | no | A chart with a fixed maximum below 0 would have crashed while drawing |
| AI-003 | 1 implementation | 0/1/1 | 0 / 1, 1 accepted risk | 490 s, 229,486 tokens without cached input | no | Nothing to change; confirmed in the source that tracked changes and undo work as before |
| AI-006 | 1 implementation | 0/1/1 | 1 / 0, 1 accepted risk | 262 s, 161,832 tokens without cached input | no | A document of which only the formatting is locked would have been refused |
