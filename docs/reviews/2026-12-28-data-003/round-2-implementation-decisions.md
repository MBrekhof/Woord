# Round 2, implementation: decisions

Reviewer: Gemini (agy, gemini-4-neon-high), conversation `c0a4681b-2cef-4975-9893-f9ca69c0efc7`. 507 s, one run. Input 84,838 tokens (another 187,690 cached),
output 71,848. Not priced by the tool.

Result: 2 / 5 / 1 (blocking / should-fix / accepted risk). Of round 1 it calls F3 and F4 not fixed; those are G1 and G2 here. F5c and F10 are obsolete, all others fixed.
The findings are numbered here in the order of the review.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| G1 The password as it stands in JSON, or a secret in another error or a redirect, ends up in a message | TAKEN | One check for the password, the same in JSON and the token, before any text of the server is shown. With tests | `XafApi.HasSecret` |
| G2a A link back to the first page with `'` instead of `%27` counts as a new page | TAKEN | Queries are compared as they read. With a test | `XafApi.ReadAsync` |
| G2b A link to `/api/odata/Page2/Employee` is taken for one to `Employee` | TAKEN | The whole path from `/api/odata/` has to fit. With a test | `XafApi.ReadAsync` |
| G3 A space between `?` and the first option | TAKEN | With a test | `XafApi.Options` |
| G4 The expression for the offset of a date on a very long text | TAKEN | Text of fewer than 10 or more than 35 characters is no date | `XafApi.Records.Date` |
| G5 `1e309` gives an exception | REJECTED | .NET reads it as infinity; now a test shows that | `Numbers_of_a_column_are_of_one_kind` |
| G6 A column with numbers and text cannot be sorted | TAKEN | Then the whole column becomes text. That the grid fails was not tried | `XafApi.Records.Settle` |
| G7 A field with a space in its name that is equal to a flattened one | ACCEPTED-RISK | A name in OData, C# or XAF has no spaces | |
| G8 After another user name the records of the old user stay on show | TAKEN | The preview goes when the address, the name or the password changes. With a test | `DataSourceForm` |

The assumptions it lists: options that are encoded completely work on the real Web API (tried with `$expand=Department($select=Title)`); closing the window while it signs in and a server
without entities have a test now (`The_window_can_close_while_it_signs_in`). Not tried: XPO, and a real Web API that divides its answer into pages.

**Fixed after the last review**, read by no reviewer: G1, G2, G3, G4, G6 and G8, about 25 lines, all but G4 with a test.
