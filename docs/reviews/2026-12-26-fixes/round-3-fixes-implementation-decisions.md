# Round 3, the fixes in c18c39f: decisions

- **Reviewer:** Gemini through `agy`, model `gemini-4-neon-xhigh`, conversation `3ad5fde4-37bb-451e-8dab-ead7846e13a5`
- **Time:** 1325 s. **Tokens:** 829,582 input, 12,110,854 cache read, 157,268 output (986,850 in all). Not priced by the tool.
- **Counts:** 6/5/0 (blocking / should-fix / accepted risk). Reviewed commit: `c18c39f`.
- **Result:** 11 taken, 3 of them differently.
- **Earlier findings, as the reviewer sees them:** FIXED F2, F4, F-01, F-03, F-04, F-05, F-09, F-10, F-14, F-15, F-16. NOT FIXED or only in
  part: F1, F3, F6, F7, F8, F9, F-02, F-06, F-12; what was missing is in the table below.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| R3-01 text in a form that is drawn without a matrix is shifted | TAKEN | Reproduced. No matrix means the coordinates of the page | `Text_in_a_form_that_is_drawn_in_place` |
| R3-02 lines of a scan with one unclear letter are lost | TAKEN-DIFFERENTLY | The confidence of a line is indeed that of its worst word. Normal and blurred scans stay far above the limit (0.53 and up); only a very speckled one got below it. A line now is doubtful when all of its words are | `ReadScan`; measured on seven scans, no test |
| R3-03 a date beside an address, or remarks in a table, move below it | TAKEN | Both reproduced. The column before has to be wrapped text now: six lines or more, and most of them not starting with a capital | `A_date_beside_an_address_...`, `Remarks_in_the_last_column_...` |
| R3-04 columns of a full page read across | TAKEN | Reproduced. Both places now use the same limit. 600 lines that all start somewhere else: 0.4 s | `A_full_page_with_a_line_that_ends_just_before_the_second_column` |
| R3-05 keys lost when a list is saved from an old copy | TAKEN-DIFFERENTLY | Plain in the code. The settings are read again when Models or MCP Servers opens, and neither opens when that fails. Checked in the real window. The same list open in two windows at once: the last one wins, accepted | `Form1.ReloadSettings`; run by hand |
| R3-06 a cover with photos is taken for a scan | TAKEN | Reproduced. Strips may not have white between them, and a sheet with margins has to be nearly as wide and as high as the page | `A_cover_with_photos_is_not_a_scan` |
| R3-07 closing while a server is tested or starts | TAKEN | Test and close reproduced, for a command and for an address. The other three were read in the code | `Closing_during_a_test_of_a_server_ends_it`, `Closing_at_any_moment_leaves_nothing_behind` |
| R3-08 saving fails while another window reads, and leaves a file with keys | TAKEN-DIFFERENTLY | Both reproduced. Sharing the file was not enough, so reading takes its turn too | `A_window_that_starts_does_not_stop_another_from_saving`, `A_settings_file_that_may_not_be_written_leaves_no_copy` |
| R3-09 the model is told that a paragraph end stayed when it is gone | TAKEN | Both reproduced | `Says_that_the_end_of_the_paragraph_stayed_only_when_it_did` |
| R3-10 the chat goes on behind the save question of New and Open | TAKEN | The question itself stops the chat now. Checked in the real window with New | `Form1.ConfirmClose`; run by hand |
| R3-11 the dialogs do not scale on a screen above 100% | TAKEN | Measured: the size was applied before there was anything on the form. **The check at 200% in round 2 was wrong**, it changed the scale afterwards. Now checked with a build that starts at 200% | the five dialogs; looked at by hand |

Also taken from the answers: a dash with an amount far behind it is an empty amount and not a list mark, a quoted path of a
database file may have an equals sign, and a time stored as UTC has a test.

## Checked against real files

The 70 sample PDFs, `c18c39f` against this version: one document differs (it is there twice). Three boxes that partly overlap
now stand where they are drawn, because of R3-01.

## Fixed after the last review

Everything in the table is unreviewed code, about 150 lines, nearly all of it with a test that failed before. No new round: the
rule is to commit when the findings are fixed and have tests.

What Martin can see: dialogs at the right size on a screen above 100%; Models and MCP Servers always show what was saved last.
