# Round 2, PDF + mail merge as built: decisions

- **Reviewer:** Gemini through `agy`, model `gemini-4-neon-xhigh`, conversation `c3d971c5-4814-49cf-8c62-d0360922b2c8`
- **Time:** 1180 s. **Tokens:** 235,854 input, 2,714,911 cache read, 167,188 output (403,042 in all). Not priced by the tool.
- **Counts:** 8/7/1 (blocking / should-fix / accepted risk). Reviewed commit: `5aa5dc9`.
- **Result:** 12 taken (some in part), 2 rejected, 2 accepted risk.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| F-01 crash on text of only control characters | TAKEN | Reproduced; such text is now left out where lines are built | `A_mark_without_a_letter_at_the_page_break_does_not_stop_the_conversion` |
| F-02 columns read across | TAKEN | All three cases reproduced: three columns, a short last column, a full page with a title | `Three_columns_...`, `The_last_page_of_an_article_...`, `A_full_page_with_a_title_above_two_columns` |
| F-03 table headings and chapter titles become the page header | TAKEN | Both reproduced. "Part 1" and "Part 2" on two pages: rejected, the header prints the same text | `The_header_row_of_a_table_stays_in_the_table`, `A_chapter_title_does_not_become_...` |
| F-04 contents with dots, nested lists, dashes in tables | TAKEN | All three reproduced | `Contents_with_dots_...`, `A_nested_list_...`, `A_table_without_lines_keeps_its_rows` |
| F-05 pictures cut from a scan are never released | TAKEN | They are plain bytes now, so there is nothing to release. All pages in memory at once: accepted | `PdfToDocumentConverter.Cut` |
| F-06 scans with margins, in strips, dark, or signed | TAKEN | All four reproduced; signatures were lost. Left: a signature written through typed text is still lost (PDF-002), and text in a shaded box stays a picture | `A_scan_with_white_margins_...`, `A_scan_in_strips_...`, `A_dark_scan_...`, `A_signature_on_a_scan_is_kept` |
| F-07 a query with its own COMMIT is not rolled back | ACCEPTED-RISK | The user types the query. The rollback is there for accidents, and a COMMIT is not one | |
| F-08 template saved with the values of a record; opened template counts as changed | ACCEPTED-RISK / REJECTED | The first part is true and Word does the same: the fields stay fields. The second does not happen: the old version opened the template with `Modified=False` | run by hand |
| F-09 a text that mentions `%PDF-` is taken for a PDF | TAKEN | Reproduced | `Recognises_a_pdf_by_content_not_by_extension` |
| F-10 name and title of the window | TAKEN | The title after Save As reproduced in the real window. The other three read in the code | `Form1`; no test |
| F-11 dropping a PDF on the text | REJECTED | DevExpress only opens a dropped file when it knows the format: `.pdf` and `.xlsx` give Undefined, so nothing happens. A dropped document asks to save first | run by hand |
| F-12 floating pictures, CropBox, turned forms | TAKEN | The test for forms showed a worse fault, see below. The other two are small and were read, not reproduced | `Text_in_a_form_...` (two tests), `A_picture_beside_text_stays_on_its_page` |
| F-13 slow on full pages | REJECTED | Measured on the new code: 1 ms for 200 lines, 0.6 s for 9,900 rules | measured |
| F-14 weak tests, small risks in the merge | TAKEN | Tests added or made strict; the code was right in all three | `Cancel_while_the_file_is_written_...`, `Numbered_lists_start_again_in_every_letter`, `Damaged_file_...` |
| F-15 code page, times in UTC | TAKEN | The code page of this Windows; a `datetimeoffset` in UTC becomes local. `TimeOnly` prints well as it is | `MergeSource`; no test on another code page |
| F-16 no records, `=` in the name of a database file | TAKEN | Only the file name; the screens never let an empty table through | `A_database_file_may_have_an_equals_sign_in_its_name` |

## Found while checking F-12

DevExpress 26.2.3 loses the place of a form (a piece of page that is drawn as one object): `FormFragmentLoader` overwrites `Location`
with the corner of the form's own box. Text in a form that is moved or turned landed in the wrong place. Woord now reads the
matrix from an internal member and falls back to `Location` when that is gone. Not reported to DevExpress.

## Checked against real files

70 sample PDFs, old version against new: 63 convert, 7 are damaged or locked in both. The text of three changed, all for the
better: a balance sheet keeps its amounts on the right row, and the labels of a chart stand where they belong. Two others only
got a note about a page that is mostly a picture.

## Fixed after the last review

Everything marked TAKEN is unreviewed code. Largest: the reading order in `PdfLayout.cs` and the scans in
`PdfToDocumentConverter.cs` and `ScanPictures.cs`.

What Martin can see: signatures on scans are kept as pictures; columns, contents pages and lists come out better; a note in the
status bar when a picture on a page may hold text that was not read.
