# Round 1, plan: decisions

Reviewer: Gemini (agy, gemini-4-neon-high), conversation `07180248-0878-4e67-a8d8-3d744facdf77`. 627 s, one run. Input 159,422 tokens (another 726,840 cached),
output 83,551. Not priced by the tool.

Result: 9 / 4 / 1 (blocking / should-fix / accepted risk). The findings have no numbers of their own; these are in the order of the review.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| F1 An address without a slash at the end sends the login to another application on the server | TAKEN | The plan did not say it; `XafApi.Root` always ends with a slash. With a test | `XafApi.Root` |
| F2 The name of an entity could point to another server | TAKEN | Only the name is read, never the url, and it has to be a plain name (`\w+`), also when it comes from the settings. With a test | `XafApi.ReadAsync` |
| F3 A next link with its paging in the path gives wrong records | TAKEN | The link has to end with the same entity and have a query, else an error; relative links work; the first query counts as seen. No maximum of pages: the user can cancel | `XafApi.ReadAsync` |
| F4 A password in the address, or in the text of a 401, ends up in a message | TAKEN | Messages use the cleaned address. The text of a 401 only when it is plain text or a JSON string, one line of at most 200 characters, without the password | `XafApi.LoginAsync` |
| F5a `&` inside quotes in the filter | TAKEN | Split outside quotes only. With a test | `XafApi.Options` |
| F5b A `$top` of the user, and the second try | TAKEN | Then Woord adds none; the second try uses the same token | `XafApi.ReadAsync` |
| F5c Reading no more than needed when `$top` is refused | REJECTED | The template of XAF allows 100, exactly the preview. The sentence in the plan was wrong and is gone: then the whole answer is read | plan |
| F6 Very small numbers become 0, and a column with several kinds of numbers cannot be sorted | TAKEN | One kind for the whole column. The part about `G29` is not right: that format drops the zeros at the end | `XafApi.Settle` |
| F7 A collection in pages gives a number that is too low | TAKEN-DIFFERENTLY | It shows as `50+` | `XafApi.Collect` |
| F8 `$expand` in `$expand`, and names that differ in capitals only | TAKEN | Read as deep as it goes; columns are found by their path, not by their name. With a test | `XafApi.Collect` |
| F9 `DateOnly`, and the year 1 with an offset | TAKEN | The text without its offset is read as a date, so there is no moment before the year 1. With a test | `XafApi.Settle` |
| F10 Binary fields arrive as text | ACCEPTED-RISK | Pictures and files of XAF are references, which are not in the answer. `$select` leaves out others; in the README | README |
| F11 A source without a name is dropped at Save | TAKEN | `IsEmpty` counts the new fields. With a test | `MergeSource.IsEmpty` |
| F12 The password stays with a source that is no longer an XAF application | TAKEN | The fields are kept only for that kind. The password is not trimmed. With a test. A connection string keeps behaving as it did | `DataSourceForm.Choice` |
| F13 The panel stays enabled while reading | TAKEN | With a test | `DataSourceForm.SetEnabled` |
| F14 The list of sheets copied to the list of entities: two logins, a list of another source, a note that disappears | TAKEN | No list is read at a preview; the list goes with the source; the note is a label of its own; an empty list says so. Choosing the same entity again shows no preview: the button does | `DataSourceForm` |

Assumptions that no test proves: XPO answers as EF Core does; a real XAF Web API that divides its answer into pages. Both are in the plan under Not tried.
