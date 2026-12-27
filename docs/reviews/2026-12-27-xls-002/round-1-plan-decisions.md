# Round 1, plan: decisions

Reviewer: Gemini (agy), `gemini-4-neon-high`, conversation `cdb0a480-46be-4553-9a2d-7d71cb251d00`. 657 s, one run. Input 309,443 tokens
(another 4,581,363 cached), output 61,301. Not priced by the tool.

Result: 5 / 9 / 1 (blocking / should-fix / accepted risk).

While the review ran, Claude found finding 7 as well, and had settled on writing to a stream.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 `File.Replace` can leave no target at all | TAKEN-DIFFERENTLY | The copy of step 6 makes the target again (`OpenOrCreate`), and the temporary file stays when that fails. No backup: that would be one more file to leave behind | `SafeFile.Write` |
| 2 `overwrite: false` was not in the steps | TAKEN | Refused first, and `File.Move` without overwriting | `SafeFile.Write` |
| 3 `ignoreMetadataErrors` | TAKEN | Without it every save on such a share would be a copy in place | `SafeFile.Write` |
| 4 `ResolveLinkTarget` throws for a new file | TAKEN | `FileInfo.LinkTarget` first | `SafeFile.Write` |
| 5 Opening the temporary file again to flush it | TAKEN | One stream, flushed before it closes | `SafeFile.Write` |
| 6 Needs room for two files; `SetLength` after the copy; OneDrive | ACCEPTED-RISK | Room for two is the price of keeping the old one. `SetLength` comes after the copy. OneDrive was not tried | plan |
| 7 The temporary name ends up in the workbook | TAKEN | Read in `FileInfoHelper` and the exporters. Stream, with the real name set before | `SheetForm.Save` |
| 8 The temporary name as title of a PDF | TAKEN | Read in `MergeWithDocumentProperties`. The stream is not a `FileStream`; the title then comes from the document | `SafeFile.Write` |
| 9 MHT needs the real path too | TAKEN | The path goes along as parameter, for every format; nothing to put back | `Form1.SaveTo` |
| 10 Title of the window, revision, `isSaveAs` at the first Ctrl+S | TAKEN | The name changes only after the file is there. `isSaveAs` follows the dialog. That a failed save raises the revision number is as it was | `Form1.Save` |
| 11 A template has a name but the format `Undefined` | TAKEN | Read in `SetupSaveOptions` | both `Save` methods |
| 12 Cursor, owner, services, commands, the list of data validation | TAKEN | Commands derived from those of DevExpress | both windows |
| 13 Ctrl+S in the comment pane goes past the command factory | REJECTED | True for a `RichEditCommentControl`, but Woord has none: nothing in the DevExpress sources or in Woord makes one, and nobody listens to `ReviewingPaneShown`. The Reviewing Pane button does nothing; that has a card of its own | board |
| 14 `ConfirmClose` and the test call the control directly | TAKEN | Both go through `Form1.Save`, which throws; the message is around it | `Form1.SaveOrTell` |
| 15 Exports from Print Preview | ACCEPTED-RISK | An export is a copy; the document is not at stake | plan, Not in it |

Assumptions: 1 is covered by the tests of both windows. 3 and 4 no longer apply. 6 is as it was before this change. 2 (shares, exFAT, OneDrive)
and 5 (the AI behaviours never save) have no test.
