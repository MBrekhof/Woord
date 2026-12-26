# PDF-001 diff review, round 1: decisions

- Reviewer: in-session Anthropic subagent (session model), 806 s, 38 tool calls, 235,385 tokens, cost not priced.
- Counts: 11 findings, 10 reproduced and 1 (the export name) by reading the code. All 11 taken.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 Two tables in a row crash or merge | TAKEN | A paragraph between them; the reviewer's fuzz test now has 0 failures in 1,200 PDFs (was 37 in 400) | `Two_tables_in_a_row_stay_two_tables` |
| 2 A stamp on a scan loses the page | TAKEN | Hidden text is counted apart from visible text; little visible text on a page-wide picture still goes to OCR | `A_stamp_on_a_scan_does_not_stop_the_recognition` |
| 3 A photo is replaced by the words in it | TAKEN-DIFFERENTLY | What the text does not cover is cut out of the scan and kept, so photos and logos on scanned letters survive too | `ScanPictures`, `A_photo_on_a_scan_is_cut_out`, `A_photo_with_a_word_in_it_stays_a_photo` |
| 4 Differing headers are deleted | TAKEN-DIFFERENTLY | Only text that is equal, apart from the page number, on more than half of the pages is a header; the rest stays in the body | `Headers_that_differ_stay_on_their_page` |
| 5 Form values disappear | TAKEN | Field appearances are read, with the stored value as fallback; tick boxes become symbols | `Values_of_form_fields_are_part_of_the_text` |
| 6 A page with only drawings is blank | TAKEN | OCR first, otherwise the page as a picture, with a note | `A_page_with_only_a_drawing_becomes_a_picture` |
| 7 Rotated scans in the wrong order | TAKEN | Same matrix as the text reader | `A_rotated_scan_is_read_from_top_to_bottom` |
| 8 A fixed 1 becomes a page number | TAKEN | The number that follows the page is marked, not guessed | `Only_the_page_number_in_a_footer_becomes_a_field` |
| 9 Nested tables duplicate text | TAKEN | Smallest table first | `A_table_inside_a_cell_keeps_its_text_once` |
| 10 Export suggests the name of the source PDF | TAKEN | Suggests `report (converted).pdf` | `Form1.ExportToPdf` |
| 11 Hangs on drawings, Cancel ignored | TAKEN | No table detection above 10,000 lines; 1,000 pages of header detection went from 8 s to 0.06 s; Cancel is checked per page | `A_drawing_with_very_many_lines_does_not_hang`, `Cancel_stops_the_conversion` |

## Fixed after the last review

No reviewer has read the fixes above; they were checked with the tests, the reviewer's own reproductions and fuzz test,
and 14 sample PDFs. Largest new part: `ScanPictures.cs`. Found and fixed along the way:

- Two centred lines (sender above address) were joined into one.
- On a page with very few lines, a header was joined to text far below it.
- A page whose font has no letter codes came out empty; it now goes to OCR.
