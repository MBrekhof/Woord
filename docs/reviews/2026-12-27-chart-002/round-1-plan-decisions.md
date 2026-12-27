# Round 1, plan: decisions

Reviewer: Gemini (agy), `gemini-4-neon-high`, conversation `a45b3791-37c5-49d4-ad61-5990e9591d12`. 717 s, one run, 1875 steps. Input 223,313 tokens
(another 4,182,338 cached), output 77,483. Not priced by the tool.

Result: 12 / 3 / 1 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 2.1 The merged record that is showing reaches the model through `read_document` | TAKEN-DIFFERENTLY | Reproduced: "Dear Aldegonde". It is older than this card and not made worse by it, and the fix changes how `replace_text` finds text | Card AI-004 |
| 2.2 A title that refers to a cell gives a group name to the model | TAKEN | `Describe` gives only a title that is text of its own; new numbers always come with their own title | `No_answer_holds_a_value_of_the_data` |
| 2.3 An exception while describing a chart reaches the model with its message | TAKEN | "unreadable" instead | `Marks` in `DocumentTools.Charts.cs`; no test, no input known that makes DevExpress fail there |
| 3.1 `1.234` read 1000 times too large or small | TAKEN-DIFFERENTLY | No thousand starts with 0, as proposed. When both ways fit the whole column, refusing would stop every Dutch column of whole thousands; the way of Windows stays (approved design) and the answer tells the user to check | `Reads_a_column_one_way` |
| 3.2 X values lost between two ways of writing | TAKEN | `ChartNumbers.X` holds the numbers | `Scatter_keeps_the_numbers_apart_from_how_they_are_written` |
| 3.3 Seconds, decimal scale, overflow, mixed columns of a database | TAKEN | Seconds in the label when there are any; `10` and `10.00` are one group; sums have to be finite; true, NaN and dates are no numbers | `Puts_numbers_and_dates_in_order`, `Reads_what_a_database_gives` |
| 3.4 Age groups such as 1-5 sorted as dates | TAKEN | A date needs a year of four digits | `Puts_numbers_and_dates_in_order` |
| 4.1 Bookmarks and comments on or around the chart | TAKEN in part | With tracked changes the copy goes without them, so nothing is doubled; a comment on the chart itself stays. A bookmark over text plus chart ends before the chart afterwards: accepted | `Counts_the_charts_that_are_there`, `A_comment_on_the_chart_stays` |
| 4.2 Insert by range and not by stream | TAKEN | That was the plan; now with tests | `In_a_table_and_next_to_a_field`, `A_floating_chart_stays_where_it_is` |
| 4.3 Links to an Excel file and the style parts of Word 2013 are lost | ACCEPTED-RISK | Saving the document does the same without any change to the chart (CHART-001). What DevExpress refuses on newer kinds gives a clear message | `Chart` in `DocumentTools.Charts.cs` |
| 4.4 The copy keeps the author of the original | TAKEN | `Revisions.AcceptAll` on the copy | `Edit` |
| 5.1 Removing a row or column with formulas, other labels, or series below each other | TAKEN | `Layout` accepts only one row or column of labels with the series beside it; formulas and titles from a cell are refused; series in rows work | `Charts_laid_out_by_someone_else` |
| 5.2 `keep`, equal names, double labels | TAKEN | Each side is filtered only when a name is found there; the same name on both sides is refused; double labels go together | `Changes_a_chart_in_one_step`, `Two_things_with_one_name` |
| 5.3 Formatting of a single slice moves up | ACCEPTED-RISK | As the reviewer says: the numbers stay right | |
| 6.1 Share only the search for the paragraph | TAKEN | `FindParagraph`; the rest of `insert_text` is as it was | `DocumentToolsTests`, unchanged apart from how it passes the field names |
| 6.2 Width of a column or cell; `SelectedText` | TAKEN in part | The narrowest column counts, and `SelectedText` has the charts, so the chat hears of a selected one. A table cell is not measured | `Fits_the_text`, `A_floating_chart_stays_where_it_is` |

Assumptions without a test (question 7): 1, 2, 3, 6, 8, 9 and 10 have one now (`A_scatter_gets_real_numbers_for_its_horizontal_axis`,
`Every_type_can_be_made_saved_and_changed`, `A_title_is_text_and_not_markup` and those above). 7: `Goes_where_it_is_asked` has a paragraph of
fixed height.

Found while trying it in the window, not by the review: this Windows writes a decimal point, so a Dutch CSV (`1.200,50`) was refused.
A decimal comma is now the third way that is tried.
